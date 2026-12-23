using System.Collections.Generic;

namespace Evaveo.MRKit.Core.Modules
{
    /// <summary>Écran du menu de partie.</summary>
    public enum PartyScreen
    {
        /// <summary>Jouer à plusieurs, rejoindre une partie ouverte, jouer seul.</summary>
        Choose,
        /// <summary>Connexion à la partie choisie.</summary>
        Joining,
        /// <summary>Partie créée ici : les autres arrivent, puis « Commencer ».</summary>
        Lobby,
    }

    /// <summary>Une partie que ce casque peut rejoindre, ou celle où il est.</summary>
    public readonly struct PartyOffer
    {
        public PartyOffer(long id, int color, int headsets, bool started)
        {
            Id = id;
            Color = color;
            Headsets = headsets;
            Started = started;
        }

        public long Id { get; }

        /// <summary>Indice de couleur : le nom de la partie à l'écran (<see cref="PartyTexts.Table"/>).</summary>
        public int Color { get; }

        public int Headsets { get; }

        public bool Started { get; }
    }

    /// <summary>
    /// Menu de partie au démarrage (module réseau) : on ne choisit pas un rôle mais une partie. L'accueil
    /// (<c>XpBootstrap</c>) le dessine et appelle ces commandes ; elles ne font rien hors de l'étape « role ».
    /// </summary>
    public interface IPartyMenu
    {
        PartyScreen Screen { get; }

        /// <summary>Le casque est sur un réseau : sinon, on ne peut que jouer seul.</summary>
        bool Online { get; }

        /// <summary>Parties ouvertes autour de ce casque, pour cette XP.</summary>
        IReadOnlyList<PartyOffer> Parties { get; }

        /// <summary>Partie rejointe ou créée (écrans Joining et Lobby).</summary>
        PartyOffer Current { get; }

        /// <summary>Clé de texte de ce qui n'a pas marché (<c>null</c> si rien).</summary>
        string Problem { get; }

        /// <summary>L'XP accepte quelqu'un qui mène la séance (faux : rôle unique sur la fiche).</summary>
        bool CanGuide { get; }

        /// <summary>Le créateur mène la séance ; sinon, tout le monde peut agir.</summary>
        bool Guide { get; set; }

        void Create();
        void Join(long partyId);
        void Launch();
        void Cancel();
        void Solo();
    }

    /// <summary>
    /// Textes du menu de partie (anglais, français) : semence de la table « Kit », et repli quand une XP publiée avant eux
    /// apporte une table qui ne les a pas.
    /// </summary>
    public static class PartyTexts
    {
        public const int Colors = 6;

        public static readonly IReadOnlyDictionary<string, (string en, string fr)> All = new Dictionary<string, (string, string)>
        {
            ["kit.party.ask"] = ("How do you want to play?", "Comment veux-tu jouer ?"),
            ["kit.party.offline"] = ("No Wi-Fi. To play together, connect this headset to the same network as the others.",
                "Pas de Wi-Fi. Pour jouer à plusieurs, connecte ce casque au même réseau que les autres."),
            ["kit.party.create"] = ("Play together", "Jouer à plusieurs"),
            ["kit.party.new"] = ("New game", "Nouvelle partie"),
            ["kit.party.solo"] = ("Play alone", "Jouer seul"),
            ["kit.party.join"] = ("Join the {0}", "Rejoindre la {0}"),
            ["kit.party.count"] = ("headsets: {0}", "casques : {0}"),
            ["kit.party.started"] = ("already started", "déjà commencée"),
            ["kit.party.joining"] = ("Joining the {0}…", "Connexion à la {0}…"),
            ["kit.party.failed"] = ("Could not join. Check that the headsets are on the same Wi-Fi, then try again.",
                "Connexion impossible. Vérifie que les casques sont sur le même Wi-Fi, puis réessaie."),
            ["kit.party.lobby"] = ("The other headsets can now join.", "Les autres casques peuvent maintenant rejoindre."),
            ["kit.party.guide.on"] = ("I lead the session: yes", "Je guide la séance : oui"),
            ["kit.party.guide.off"] = ("I lead the session: no", "Je guide la séance : non"),
            ["kit.party.cancel"] = ("Cancel", "Annuler"),
            ["kit.party.waiting"] = ("You are in. The game is about to start…", "Tu es dans la partie. Elle va bientôt commencer…"),
            ["kit.party.wifilost"] = ("Wi-Fi lost: this headset is no longer linked to the others.",
                "Wi-Fi perdu : ce casque n'est plus relié aux autres."),
            ["kit.party.table.0"] = ("blue table", "table bleue"),
            ["kit.party.table.1"] = ("red table", "table rouge"),
            ["kit.party.table.2"] = ("green table", "table verte"),
            ["kit.party.table.3"] = ("yellow table", "table jaune"),
            ["kit.party.table.4"] = ("purple table", "table violette"),
            ["kit.party.table.5"] = ("orange table", "table orange"),
            ["kit.corners.first.create"] = ("Orient the table: four « Corner » targets sit on its corners. Pinch with the ray (or touch) the two corners of the edge where you stand. The others must pinch the same two.",
                "Oriente la table : quatre cibles « Coin » sont posées sur ses coins. Pince au laser (ou touche du doigt) les deux coins du bord où tu te tiens. Les autres devront pincer les deux mêmes."),
            ["kit.corners.first.join"] = ("Orient the table: four « Corner » targets sit on its corners. Pinch with the ray (or touch) the same two corners as the person who opened the game.",
                "Oriente la table : quatre cibles « Coin » sont posées sur ses coins. Pince au laser (ou touche du doigt) les deux mêmes coins que la personne qui a ouvert la partie."),
        };

        /// <summary>Texte de la clé dans la langue courante ; repli ci-dessus si la table ne l'a pas.</summary>
        public static string Get(string key)
        {
            var fallback = All.TryGetValue(key, out var t) ? (TextSources.Language == "en" ? t.en : t.fr) : key;
            return TextSources.Current.Get("Kit", key, fallback);
        }

        /// <summary>« table bleue »…</summary>
        public static string Table(int color) => Get("kit.party.table." + ((color % Colors + Colors) % Colors));
    }
}
