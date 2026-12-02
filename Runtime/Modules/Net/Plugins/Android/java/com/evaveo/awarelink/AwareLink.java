package com.evaveo.awarelink;

import android.content.Context;
import android.net.ConnectivityManager;
import android.net.Network;
import android.net.NetworkCapabilities;
import android.net.NetworkRequest;
import android.net.wifi.aware.AttachCallback;
import android.net.wifi.aware.DiscoverySessionCallback;
import android.net.wifi.aware.PeerHandle;
import android.net.wifi.aware.PublishConfig;
import android.net.wifi.aware.PublishDiscoverySession;
import android.net.wifi.aware.SubscribeConfig;
import android.net.wifi.aware.SubscribeDiscoverySession;
import android.net.wifi.aware.WifiAwareManager;
import android.net.wifi.aware.WifiAwareNetworkInfo;
import android.net.wifi.aware.WifiAwareNetworkSpecifier;
import android.net.wifi.aware.WifiAwareSession;
import android.os.Handler;
import android.os.HandlerThread;
import android.util.Log;

import java.io.BufferedReader;
import java.io.InputStreamReader;
import java.io.OutputStream;
import java.net.Inet6Address;
import java.net.ServerSocket;
import java.net.Socket;
import java.nio.charset.StandardCharsets;
import java.util.ArrayList;
import java.util.HashSet;
import java.util.List;
import java.util.Map;
import java.util.Set;
import java.util.concurrent.ConcurrentHashMap;
import java.util.concurrent.ConcurrentLinkedQueue;
import java.util.concurrent.ExecutorService;
import java.util.concurrent.Executors;
import java.util.concurrent.atomic.AtomicInteger;

/**
 * Wi-Fi Aware (NAN) peer-to-peer link, driven from Unity.
 *
 * <p>No access point, no router, no pairing: the host publishes a service, clients subscribe, and a
 * Wi-Fi Aware data path (NDP) is opened directly between the host and each client.</p>
 *
 * <p>The host accepts <em>several</em> clients: every client that says "join" gets its own NDP, all
 * of them landing on one server socket. Each accepted socket is a numbered peer (1, 2, 3...). The
 * client side has a single peer, the host, numbered 0.</p>
 *
 * <p>Sockets stay open and carry newline-terminated text lines both ways ({@link #sendLine},
 * {@link #pollLines}). The first line on every socket is the "hello" / "ack" handshake that proves
 * the data path; it is consumed here and never reaches Unity.</p>
 *
 * <p>Unity never receives callbacks. It polls {@link #getState()}, {@link #getPeers()},
 * {@link #pollLines()} and {@link #drainLog()}, which keeps all threading on this side and avoids
 * UnitySendMessage. Writes go through a single writer thread so Unity's main thread never blocks on
 * the radio.</p>
 *
 * <p>Requires {@code android.permission.NEARBY_WIFI_DEVICES} with {@code neverForLocation}. Without
 * that flag the framework demands device location to be switched on and throws
 * {@code SecurityException: Location mode is disabled for the device}.</p>
 */
public final class AwareLink {

    private static final String TAG = "AwareLink";
    private static final String PASSPHRASE = "godmode-aware-psk";
    private static final String HELLO = "hello";
    private static final String ACK = "ack";

    /** Matches the C# AwareState enum, ordinal for ordinal. */
    public static final int STATE_IDLE = 0;
    public static final int STATE_UNSUPPORTED = 1;
    public static final int STATE_ATTACHING = 2;
    public static final int STATE_ADVERTISING = 3;
    public static final int STATE_SEARCHING = 4;
    public static final int STATE_PEER_FOUND = 5;
    public static final int STATE_CONNECTED = 6;
    public static final int STATE_FAILED = 7;

    private static AwareLink s_Instance;

    private final ConcurrentLinkedQueue<String> m_Log = new ConcurrentLinkedQueue<String>();
    private final ConcurrentLinkedQueue<String> m_Inbox = new ConcurrentLinkedQueue<String>();
    private final Map<Integer, Socket> m_Sockets = new ConcurrentHashMap<Integer, Socket>();
    private final List<ConnectivityManager.NetworkCallback> m_NetworkCallbacks =
            new ArrayList<ConnectivityManager.NetworkCallback>();
    private final Set<Integer> m_JoinedPeerIds = new HashSet<Integer>();
    private final AtomicInteger m_NextPeer = new AtomicInteger(1);
    private final ExecutorService m_Writer = Executors.newSingleThreadExecutor();

    private Context m_Context;
    private WifiAwareManager m_Aware;
    private ConnectivityManager m_Connectivity;
    private Handler m_Handler;
    private HandlerThread m_Thread;

    private volatile int m_State = STATE_IDLE;
    private volatile String m_PeerAddress = "";
    private volatile boolean m_IsHost;
    private volatile boolean m_ClientConnecting;

    private WifiAwareSession m_Session;
    private PublishDiscoverySession m_PublishSession;
    private SubscribeDiscoverySession m_SubscribeSession;
    private ServerSocket m_ServerSocket;

    /** Unity calls this through AndroidJavaObject; keep the no-arg constructor public. */
    public AwareLink() {
        s_Instance = this;
    }

    public static AwareLink instance() {
        if (s_Instance == null)
            s_Instance = new AwareLink();
        return s_Instance;
    }

    // ---------------------------------------------------------------- polling surface for Unity

    public int getState() {
        return m_State;
    }

    public String getPeerAddress() {
        return m_PeerAddress;
    }

    public boolean isHost() {
        return m_IsHost;
    }

    /** Connected peers, comma separated ("1,2,4"). Client side: "0" once the host socket is up. */
    public String getPeers() {
        StringBuilder sb = new StringBuilder();
        for (Integer peer : m_Sockets.keySet()) {
            if (sb.length() > 0)
                sb.append(',');
            sb.append(peer);
        }
        return sb.toString();
    }

    /** Drains received lines as "peer\tline", newline separated. Empty string when there is nothing new. */
    public String pollLines() {
        return drain(m_Inbox);
    }

    /** Drains queued log lines, newline separated. Empty string when there is nothing new. */
    public String drainLog() {
        return drain(m_Log);
    }

    /** Host: to every connected client. Client: to the host. Never blocks the caller. */
    public void sendLine(final String line) {
        if (line == null || line.indexOf('\n') >= 0) {
            log("sendLine: refused a null or multi-line message");
            return;
        }

        m_Writer.execute(new Runnable() {
            public void run() {
                byte[] bytes = (line + "\n").getBytes(StandardCharsets.UTF_8);
                for (Map.Entry<Integer, Socket> entry : m_Sockets.entrySet()) {
                    try {
                        OutputStream out = entry.getValue().getOutputStream();
                        out.write(bytes);
                        out.flush();
                    } catch (Exception e) {
                        log("write to peer " + entry.getKey() + " failed: " + e);
                        dropPeer(entry.getKey());
                    }
                }
            }
        });
    }

    // ---------------------------------------------------------------------------- lifecycle

    /**
     * @param context the Unity activity, passed from C#.
     * @return true when this device exposes Wi-Fi Aware at all.
     */
    public boolean init(Context context) {
        m_Context = context.getApplicationContext();

        boolean hasFeature = m_Context.getPackageManager()
                .hasSystemFeature("android.hardware.wifi.aware");
        log("hasSystemFeature(wifi.aware) = " + hasFeature);

        if (!hasFeature) {
            m_State = STATE_UNSUPPORTED;
            log("this device has no Wi-Fi Aware radio (Quest 3S and most phones); use a fallback link");
            return false;
        }

        m_Aware = (WifiAwareManager) m_Context.getSystemService(Context.WIFI_AWARE_SERVICE);
        m_Connectivity = (ConnectivityManager) m_Context.getSystemService(Context.CONNECTIVITY_SERVICE);

        if (m_Aware == null) {
            m_State = STATE_UNSUPPORTED;
            log("WifiAwareManager is null although the feature is declared");
            return false;
        }

        log("WifiAwareManager.isAvailable = " + m_Aware.isAvailable());

        if (m_Thread == null) {
            m_Thread = new HandlerThread("AwareLink");
            m_Thread.start();
            m_Handler = new Handler(m_Thread.getLooper());
        }

        m_State = STATE_IDLE;
        return true;
    }

    public void startHost(String serviceName) {
        m_IsHost = true;
        attachThen(serviceName, true);
    }

    public void startClient(String serviceName) {
        m_IsHost = false;
        attachThen(serviceName, false);
    }

    public void stop() {
        log("stop() requested");

        synchronized (m_NetworkCallbacks) {
            for (ConnectivityManager.NetworkCallback callback : m_NetworkCallbacks) {
                try {
                    m_Connectivity.unregisterNetworkCallback(callback);
                } catch (Exception e) {
                    log("unregisterNetworkCallback: " + e);
                }
            }
            m_NetworkCallbacks.clear();
        }

        // Release the process-wide binding, otherwise every later socket keeps trying to use a
        // torn-down Aware network and the app looks offline for no visible reason.
        try {
            if (m_Connectivity != null)
                m_Connectivity.bindProcessToNetwork(null);
        } catch (Exception e) {
            log("bindProcessToNetwork(null): " + e);
        }

        for (Integer peer : new ArrayList<Integer>(m_Sockets.keySet()))
            dropPeer(peer);
        closeServerQuietly();

        if (m_PublishSession != null) {
            m_PublishSession.close();
            m_PublishSession = null;
        }
        if (m_SubscribeSession != null) {
            m_SubscribeSession.close();
            m_SubscribeSession = null;
        }
        if (m_Session != null) {
            m_Session.close();
            m_Session = null;
        }

        synchronized (m_JoinedPeerIds) {
            m_JoinedPeerIds.clear();
        }
        m_Inbox.clear();
        m_ClientConnecting = false;
        m_PeerAddress = "";
        m_State = STATE_IDLE;
        log("stopped, back to idle");
    }

    // ------------------------------------------------------------------------ implementation

    private void attachThen(final String serviceName, final boolean host) {
        if (m_Aware == null) {
            m_State = STATE_UNSUPPORTED;
            log("startHost/startClient called before a successful init()");
            return;
        }

        m_State = STATE_ATTACHING;
        log("attaching to the Aware stack (role=" + (host ? "HOST" : "CLIENT")
                + ", service=" + serviceName + ")");

        try {
            m_Aware.attach(new AttachCallback() {
                @Override
                public void onAttached(WifiAwareSession session) {
                    m_Session = session;
                    log("attached");
                    if (host)
                        publish(serviceName);
                    else
                        subscribe(serviceName);
                }

                @Override
                public void onAttachFailed() {
                    m_State = STATE_FAILED;
                    log("attach FAILED");
                }
            }, m_Handler);
        } catch (SecurityException e) {
            m_State = STATE_FAILED;
            log("SecurityException on attach: " + e.getMessage()
                    + " -- check NEARBY_WIFI_DEVICES with neverForLocation in the manifest");
        }
    }

    private void publish(String serviceName) {
        PublishConfig config = new PublishConfig.Builder().setServiceName(serviceName).build();

        m_Session.publish(config, new DiscoverySessionCallback() {
            @Override
            public void onPublishStarted(PublishDiscoverySession session) {
                m_PublishSession = session;
                m_State = STATE_ADVERTISING;
                log("publishing, waiting for peers");
            }

            @Override
            public void onSessionConfigFailed() {
                m_State = STATE_FAILED;
                log("publish config FAILED");
            }

            @Override
            public void onMessageReceived(PeerHandle peer, byte[] message) {
                // A client may repeat its "join" while its discovery retries; one NDP per client.
                synchronized (m_JoinedPeerIds) {
                    if (!m_JoinedPeerIds.add(peer.hashCode())) {
                        log("duplicate join ignored");
                        return;
                    }
                }
                if (m_State != STATE_CONNECTED)
                    m_State = STATE_PEER_FOUND;
                log("peer said: " + new String(message, StandardCharsets.UTF_8));
                openServerAndRequestNetwork(peer);
            }
        }, m_Handler);
    }

    private void subscribe(String serviceName) {
        SubscribeConfig config = new SubscribeConfig.Builder().setServiceName(serviceName).build();

        m_Session.subscribe(config, new DiscoverySessionCallback() {
            @Override
            public void onSubscribeStarted(SubscribeDiscoverySession session) {
                m_SubscribeSession = session;
                m_State = STATE_SEARCHING;
                log("subscribed, searching for a host");
            }

            @Override
            public void onSessionConfigFailed() {
                m_State = STATE_FAILED;
                log("subscribe config FAILED");
            }

            @Override
            public void onServiceDiscovered(PeerHandle peer, byte[] info, List<byte[]> filter) {
                m_State = STATE_PEER_FOUND;
                log("host discovered");

                // The host only learns our PeerHandle when it receives a message, and it needs it
                // to build its side of the network specifier.
                m_SubscribeSession.sendMessage(peer, 1, "join".getBytes(StandardCharsets.UTF_8));

                WifiAwareNetworkSpecifier spec =
                        new WifiAwareNetworkSpecifier.Builder(m_SubscribeSession, peer)
                                .setPskPassphrase(PASSPHRASE)
                                .build();
                requestNetwork(spec, true);
            }

            @Override
            public void onMessageSendFailed(int messageId) {
                log("could not reach the host (message " + messageId + " failed)");
            }
        }, m_Handler);
    }

    /** One server socket for all clients; each client then gets its own NDP pointed at its port. */
    private void openServerAndRequestNetwork(PeerHandle peer) {
        try {
            if (m_ServerSocket == null) {
                m_ServerSocket = new ServerSocket(0);
                startAcceptLoop(m_ServerSocket);
            }

            final int port = m_ServerSocket.getLocalPort();
            log("host listening on port " + port);

            WifiAwareNetworkSpecifier spec =
                    new WifiAwareNetworkSpecifier.Builder(m_PublishSession, peer)
                            .setPskPassphrase(PASSPHRASE)
                            .setPort(port)
                            .build();
            requestNetwork(spec, false);
        } catch (Exception e) {
            m_State = STATE_FAILED;
            log("openServerAndRequestNetwork error: " + e);
        }
    }

    private void startAcceptLoop(final ServerSocket server) {
        new Thread(new Runnable() {
            public void run() {
                while (!server.isClosed()) {
                    try {
                        Socket socket = server.accept();
                        int peer = m_NextPeer.getAndIncrement();
                        m_PeerAddress = String.valueOf(socket.getInetAddress());
                        log("NDP socket accepted from " + m_PeerAddress + " as peer " + peer);
                        startReader(peer, socket, true);
                    } catch (Exception e) {
                        if (!server.isClosed())
                            log("accept error: " + e);
                    }
                }
            }
        }, "AwareLink-accept").start();
    }

    /**
     * Reads lines from one socket until it closes. The first line is the handshake: the host waits
     * for "hello" and answers "ack"; the client waits for "ack". Only after it is the peer listed.
     */
    private void startReader(final int peer, final Socket socket, final boolean hostSide) {
        new Thread(new Runnable() {
            public void run() {
                try {
                    BufferedReader in = new BufferedReader(
                            new InputStreamReader(socket.getInputStream(), StandardCharsets.UTF_8));

                    String first = in.readLine();
                    if (hostSide) {
                        if (!HELLO.equals(first))
                            throw new IllegalStateException("expected '" + HELLO + "', got '" + first + "'");
                        OutputStream out = socket.getOutputStream();
                        out.write((ACK + "\n").getBytes(StandardCharsets.UTF_8));
                        out.flush();
                    } else if (!ACK.equals(first)) {
                        throw new IllegalStateException("expected '" + ACK + "', got '" + first + "'");
                    }

                    m_Sockets.put(peer, socket);
                    m_State = STATE_CONNECTED;
                    log("DATA PATH CONFIRMED (" + (hostSide ? "host" : "client") + " side, peer " + peer
                            + ", " + m_Sockets.size() + " connected)");

                    String line;
                    while ((line = in.readLine()) != null)
                        m_Inbox.add(peer + "\t" + line);

                    log("peer " + peer + " closed the socket");
                } catch (Exception e) {
                    log("peer " + peer + " reader stopped: " + e);
                }
                dropPeer(peer);
            }
        }, "AwareLink-read-" + peer).start();
    }

    private void requestNetwork(WifiAwareNetworkSpecifier spec, final boolean initiator) {
        NetworkRequest request = new NetworkRequest.Builder()
                .addTransportType(NetworkCapabilities.TRANSPORT_WIFI_AWARE)
                .setNetworkSpecifier(spec)
                .build();

        log("requesting the NDP (initiator=" + initiator + ")");

        ConnectivityManager.NetworkCallback callback = new ConnectivityManager.NetworkCallback() {
            @Override
            public void onAvailable(Network network) {
                log("NDP network available");

                // Client only: route every socket of the process over Aware, so UnityTransport needs
                // no changes. The host has one NDP per client and accepts on all of them anyway.
                if (initiator) {
                    boolean bound = m_Connectivity.bindProcessToNetwork(network);
                    log("bindProcessToNetwork = " + bound);
                }
            }

            @Override
            public void onCapabilitiesChanged(final Network network, NetworkCapabilities caps) {
                if (!initiator) {
                    log("NDP established (responder side)");
                    return;
                }

                // This callback fires again on every capability change; connect once only.
                if (m_ClientConnecting || m_Sockets.containsKey(0))
                    return;

                WifiAwareNetworkInfo info = (WifiAwareNetworkInfo) caps.getTransportInfo();
                if (info == null) {
                    log("no transport info on this callback yet, waiting");
                    return;
                }

                m_ClientConnecting = true;
                final Inet6Address address = info.getPeerIpv6Addr();
                final int port = info.getPort();
                m_PeerAddress = address + "%" + address.getScopeId() + " port " + port;
                log("peer address " + m_PeerAddress);

                new Thread(new Runnable() {
                    public void run() {
                        try {
                            Socket socket = network.getSocketFactory().createSocket(address, port);
                            OutputStream out = socket.getOutputStream();
                            out.write((HELLO + "\n").getBytes(StandardCharsets.UTF_8));
                            out.flush();
                            startReader(0, socket, false);
                        } catch (Exception e) {
                            m_State = STATE_FAILED;
                            log("socket connect error: " + e);
                        }
                        m_ClientConnecting = false;
                    }
                }, "AwareLink-connect").start();
            }

            @Override
            public void onUnavailable() {
                if (m_Sockets.isEmpty())
                    m_State = STATE_FAILED;
                log("NDP request unavailable (refused or timed out)");
            }

            @Override
            public void onLost(Network network) {
                log("NDP network lost");
                if (initiator)
                    dropPeer(0);
                if (m_Sockets.isEmpty())
                    m_State = m_IsHost ? STATE_ADVERTISING : STATE_FAILED;
            }
        };

        synchronized (m_NetworkCallbacks) {
            m_NetworkCallbacks.add(callback);
        }
        m_Connectivity.requestNetwork(request, callback);
    }

    private void dropPeer(int peer) {
        Socket socket = m_Sockets.remove(peer);
        if (socket == null)
            return;
        try {
            socket.close();
        } catch (Exception ignored) {
            // Closing a socket we are abandoning anyway.
        }
        log("peer " + peer + " dropped, " + m_Sockets.size() + " still connected");
    }

    private void closeServerQuietly() {
        if (m_ServerSocket == null)
            return;
        try {
            m_ServerSocket.close();
        } catch (Exception ignored) {
            // Closing a socket we are abandoning anyway.
        }
        m_ServerSocket = null;
    }

    private static String drain(ConcurrentLinkedQueue<String> queue) {
        if (queue.isEmpty())
            return "";

        StringBuilder sb = new StringBuilder();
        String line;
        while ((line = queue.poll()) != null) {
            if (sb.length() > 0)
                sb.append('\n');
            sb.append(line);
        }
        return sb.toString();
    }

    private void log(String message) {
        Log.i(TAG, message);
        m_Log.add(message);
    }
}
