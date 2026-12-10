using Evaveo.MRKit.VR;
using UnityEngine;

namespace Evaveo.MRKit.Table
{
    /// <summary>
    /// <see cref="ITableDriver"/> sur <see cref="RoomScan"/> / <see cref="TablePlacement"/>, posé par le module
    /// Placement.Table sur l'objet hôte. Porté de <c>XpBootstrap</c> (<c>SpawnVrRoom</c>, <c>TickFront</c>,
    /// <c>TickFallbackTable</c>) : un plateau demandé devant est reposé tant que la tête n'est pas suivie, une table
    /// scannée trouvée plus tard le prend (<c>AutoTable</c>), et la table de repli n'apparaît que sur « Table virtuelle ».
    /// </summary>
    public sealed class TablePlacementDriver : MonoBehaviour, ITableDriver
    {
        RoomScan m_Room;
        TablePlacement m_Table;
        TableSettings m_Settings;
        Transform m_Board;
        VrTable m_VrTable;
        bool m_VrRoomTried;
        bool m_FrontWanted;
        GameObject m_FallbackTable;
        Vector3 m_BoardScale = Vector3.one;

        /// <summary>Le plateau, une fois instancié par <see cref="TablePlacement"/> (null avant).</summary>
        public Transform Board => m_Board;

        public bool OnTable => m_Table != null && m_Table.Current == TablePlacement.Source.Table;

        /// <summary>VR seulement : la table de la pièce virtuelle (pièce instanciée au premier appel).</summary>
        public bool HasVrTable => VrMode.Active && VrTableOrNull() != null;

        public void Bind(RoomScan room, TablePlacement table, TableSettings settings)
        {
            m_Room = room;
            m_Table = table;
            m_Settings = settings ?? new TableSettings();
            m_Table.Bind(m_Settings.Board);
            m_Table.BoardSpawned += board =>
            {
                m_Board = board;
                m_BoardScale = board.localScale;
                ApplyPhone();
            };
            if (Evaveo.MRKit.Phone.PhoneMode.Active)
            {
                Evaveo.MRKit.Phone.PhoneMode.Changed += ApplyPhone;
                ApplyPhone();
            }
        }

        void OnDestroy() => Evaveo.MRKit.Phone.PhoneMode.Changed -= ApplyPhone;

        /// <summary>
        /// Téléphone : le plateau suit la pose et l'échelle choisies par l'utilisateur (aperçu jusqu'à « Valider »),
        /// caché tant qu'il n'a pas touché la table ou quand le suivi est perdu.
        /// </summary>
        void ApplyPhone()
        {
            if (m_Table == null || !Evaveo.MRKit.Phone.PhoneMode.Active)
                return;
            var pose = Evaveo.MRKit.Phone.PhoneMode.TablePose;
            if (pose.HasValue)
                m_Table.PlaceAt(pose.Value);
            if (m_Board == null)
                return;
            m_Board.localScale = m_BoardScale * Evaveo.MRKit.Phone.PhoneMode.TableScale;
            var visible = pose.HasValue && !Evaveo.MRKit.Phone.PhoneMode.BoardHidden;
            if (m_Board.gameObject.activeSelf != visible)
                m_Board.gameObject.SetActive(visible);
        }

        public void RequestScan()
        {
            if (m_Room != null)
                m_Room.RequestScan();
        }

        public void PlaceInFront(bool fallbackTable)
        {
            if (Evaveo.MRKit.Phone.PhoneMode.Active)
                return;   // Téléphone : jamais devant, l'utilisateur pose le plateau sur la table.
            m_FrontWanted = true;
            PlaceFront();
        }

        public void PlaceOnVrTable()
        {
            var vrTable = VrTableOrNull();
            if (vrTable != null)
                m_Table.PlaceAt(vrTable.TopPose);
        }

        void Update()
        {
            if (m_Table == null)
                return;
            // Demandé devant mais rien de posé (tête pas encore suivie) : réessayé à chaque frame.
            if (m_FrontWanted && m_Table.Current == TablePlacement.Source.None)
                PlaceFront();
            TickFallbackTable();
        }

        void PlaceFront()
        {
            if (VrMode.Active && VrTableOrNull() != null)
            {
                PlaceOnVrTable();
                return;
            }
            m_Table.PlaceInFront();   // Tête pas encore suivie : rien de posé, réessayé à la frame suivante.
            m_Table.AutoTable = true;   // Une table scannée trouvée plus tard prend encore le plateau.
        }

        /// <summary>Full VR: spawns the XP's room (settings), else the Kit's, at the world origin; once.</summary>
        VrTable VrTableOrNull()
        {
            if (m_VrRoomTried || !VrMode.Active)
                return m_VrTable;
            m_VrRoomTried = true;
            var prefab = VrMode.ResolveRoom(m_Settings?.VrRoom, VrMode.DefaultRoom);
            if (prefab == null)
            {
                Debug.LogWarning("TablePlacementDriver: full VR without a room (sheet and VRShell empty), board in front.", this);
                return null;
            }
            var room = Instantiate(prefab, Vector3.zero, Quaternion.identity);
            room.name = prefab.name;
            m_VrTable = room.GetComponentInChildren<VrTable>(true);
            return m_VrTable;
        }

        /// <summary>
        /// Mixed reality, « Table virtuelle » chosen: the XP's fallback table under the board, so the board does not
        /// float (cahier BYMP §5; document art: prop_table). Gone as soon as a real table carries the board. Never in
        /// full VR (its room has its own table).
        /// </summary>
        void TickFallbackTable()
        {
            var prefab = m_Settings.FallbackTable;
            if (prefab == null || m_Board == null || VrMode.Active)
                return;
            // Comme avant le plan 2 : la table de repli porte le plateau dès qu'il est posé devant (navigateur,
            // autorisation refusée, table introuvable, « Devant moi » ou « Table virtuelle ») — cahier BYMP §5.
            var wanted = m_Table.Current == TablePlacement.Source.Front;
            if (wanted && m_FallbackTable == null)
            {
                m_FallbackTable = Instantiate(prefab, m_Board, false);
                m_FallbackTable.name = "Table virtuelle";
                // Top of the table at the board's origin (the board sits on the table's top).
                m_FallbackTable.transform.SetLocalPositionAndRotation(Vector3.down * m_Settings.FallbackTableHeight,
                    Quaternion.Euler(0f, 180f, 0f));
            }
            if (m_FallbackTable != null && m_FallbackTable.activeSelf != wanted)
                m_FallbackTable.SetActive(wanted);
        }
    }
}
