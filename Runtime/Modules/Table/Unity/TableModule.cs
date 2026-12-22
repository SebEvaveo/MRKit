using System;
using System.Collections.Generic;
using Evaveo.MRKit.Core.Modules;
using Evaveo.MRKit.Desktop;
using Evaveo.MRKit.Permissions;
using Evaveo.MRKit.VR;
using UnityEngine;

namespace Evaveo.MRKit.Table
{
    /// <summary>
    /// Module « Placement.Table » : étapes <see cref="PermissionStep"/> (accès à la pièce scannée) puis
    /// <see cref="TableStep"/> (plateau sur la table scannée, devant le joueur, ou sur la table de la pièce VR).
    /// Pose <see cref="RoomScan"/> / <see cref="TablePlacement"/> / <see cref="SharedTablePlacement"/> (ceux de la scène
    /// s'il y en a) et <see cref="TablePlacementDriver"/> sur <see cref="MRHost.Root"/> ; enregistre <see cref="TableStartup"/>,
    /// <see cref="ITableDriver"/>, <see cref="ITablePlacement"/> et <see cref="IContentAnchor"/> (<see cref="TableMeasure"/>),
    /// ainsi que les trois composants de scan / placement pour la colocalisation.
    /// </summary>
    public sealed class TableModule : IMRModule
    {
        public const string ModuleId = "Placement.Table";

        readonly TableConfig m_Config;

        public TableModule() { }

        /// <summary>Module créé depuis la fiche : la table de repli vient de <paramref name="config"/>.</summary>
        public TableModule(TableConfig config) => m_Config = config;

        public string Id => ModuleId;

        public void Install(MRContext ctx, ICollection<IStartupStep> steps)
        {
            var host = ctx.Get<MRHost>();
            var settings = ctx.TryGet<TableSettings>(out var s) ? s : new TableSettings();
            if (m_Config != null)
            {
                settings.FallbackTable = m_Config.FallbackTable;
                settings.FallbackTableHeight = m_Config.FallbackTableHeight;
                settings.SearchSeconds = m_Config.SearchSeconds;
            }
            // Plateau et pièce VR : de la fiche (enregistrée par le point d'entrée), si les réglages ne les donnent pas.
            if (ctx.TryGet<Evaveo.MRKit.Core.ExperienceDefinition>(out var def))
            {
                if (settings.Board == null) settings.Board = def.Board;
                if (settings.VrRoom == null) settings.VrRoom = def.GetModule<Evaveo.MRKit.VR.VrConfig>()?.Room;
            }

            var room = GetOrAdd<RoomScan>(host.Root);
            var table = GetOrAdd<TablePlacement>(host.Root);
            var placement = GetOrAdd<SharedTablePlacement>(host.Root);
            var driver = host.Ensure<TablePlacementDriver>();
            driver.Bind(room, table, settings);
            var height = host.Ensure<TableHeightCheck>();
            height.Bind(table);
            ctx.Register<ITableHeightCheck>(height);

            var state = new TableStartup();
            var measure = new TableMeasure(() => driver.Board);
            ctx.Register(state);
            ctx.Register<ITableDriver>(driver);
            ctx.Register(driver);
            ctx.Register<ITablePlacement>(measure);
            ctx.Register<IContentAnchor>(measure);
            ctx.Register(room);
            ctx.Register(table);
            ctx.Register<IBoardSurface>(new TableSurface(table));
            ctx.Register(placement);

            var permissions = ctx.TryGet<RequiredPermissions>(out var p) ? p : new RequiredPermissions();
            steps.Add(new PermissionStep(state, answer => RequestPermissions(permissions, answer), host.Text));
            steps.Add(new TableStep(state, driver, settings.SearchSeconds, host.Text, height));
        }

        /// <summary>
        /// Demande une à une, par PermissionQueue, les autorisations des modules (Platform.Meta : USE_SCENE). Navigateur
        /// et VR : pas de pièce scannée, « non » tout de suite (plateau devant / table VR). Rien à demander : « oui ».
        /// </summary>
        static void RequestPermissions(RequiredPermissions permissions, Action<bool> answer)
        {
            if (DesktopMode.Active || VrMode.Active || Evaveo.MRKit.Phone.PhoneMode.Active)
            {
                answer(false);
                return;
            }
            RequestFrom(permissions.All, 0, answer);
        }

        static void RequestFrom(IReadOnlyList<string> all, int index, Action<bool> answer)
        {
            if (index >= all.Count)
            {
                answer(true);
                return;
            }
            PermissionQueue.Request(all[index], () => RequestFrom(all, index + 1, answer), _ => answer(false));
        }

        static T GetOrAdd<T>(GameObject root) where T : Component
        {
            var found = UnityEngine.Object.FindAnyObjectByType<T>();
            return found != null ? found : root.AddComponent<T>();
        }
    }

    /// <summary><see cref="IBoardSurface"/> lu sur <see cref="TablePlacement.Current"/>.</summary>
    sealed class TableSurface : IBoardSurface
    {
        readonly TablePlacement m_Table;

        public TableSurface(TablePlacement table) => m_Table = table;

        public string Surface => m_Table == null || m_Table.Current == TablePlacement.Source.None ? null : m_Table.Current.ToString();
    }
}
