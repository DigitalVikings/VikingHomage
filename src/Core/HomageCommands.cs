using System.Globalization;
using Jotunn.Entities;
using Jotunn.Managers;
using VikingLib.UI.Hub;

namespace VikingHomage.Core
{
    /// <summary>
    /// Registers cheat-gated console commands for testing favor spending, setting, and dormancy resets.
    /// </summary>
    public static class HomageCommands
    {
        private static bool _registered;

        public static void Register()
        {
            if (_registered) return;
            _registered = true;

            CommandManager.Instance.AddConsoleCommand(new SpendCommand());
            CommandManager.Instance.AddConsoleCommand(new SetCommand());
            CommandManager.Instance.AddConsoleCommand(new ResetCommand());
        }

        private static void RefreshHubIfOpen()
        {
            if (VikingHubRegistry.IsOpen)
            {
                VikingHubRegistry.RefreshActiveTab();
            }
        }

        private sealed class SpendCommand : ConsoleCommand
        {
            public override string Name => "homage_spend";
            public override string Help => "Usage: homage_spend <god> <amount> - Subtracts favor from a deity (for testing Disfavor).";
            public override bool IsCheat => true;

            public override void Run(string[] args)
            {
                Player? player = Player.m_localPlayer;
                if (player == null)
                {
                    Console.instance?.Print("No local player.");
                    return;
                }

                if (args.Length < 2 || !DeityDefinition.TryParse(args[0], out DeityId deity) ||
                    !float.TryParse(args[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float amount))
                {
                    Console.instance?.Print(Help);
                    return;
                }

                float next = FavorEngine.SpendFavor(player, deity, amount);
                RefreshHubIfOpen();
                Console.instance?.Print($"[VikingHomage] {deity} favor is now {next:F1} / {FavorEngine.GetFavorCap(player):F0} (Disfavored: {FavorEngine.IsDisfavored(player, deity)}).");
            }
        }

        private sealed class SetCommand : ConsoleCommand
        {
            public override string Name => "homage_set";
            public override string Help => "Usage: homage_set <god> <amount> - Awakens a deity and sets its favor directly.";
            public override bool IsCheat => true;

            public override void Run(string[] args)
            {
                Player? player = Player.m_localPlayer;
                if (player == null)
                {
                    Console.instance?.Print("No local player.");
                    return;
                }

                if (args.Length < 2 || !DeityDefinition.TryParse(args[0], out DeityId deity) ||
                    !float.TryParse(args[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float amount))
                {
                    Console.instance?.Print(Help);
                    return;
                }

                float next = FavorEngine.SetFavor(player, deity, amount);
                RefreshHubIfOpen();
                Console.instance?.Print($"[VikingHomage] {deity} awakened and set to {next:F1} / {FavorEngine.GetFavorCap(player):F0}.");
            }
        }

        private sealed class ResetCommand : ConsoleCommand
        {
            public override string Name => "homage_reset";
            public override string Help => "Usage: homage_reset [god] - Resets one or all deities back to Dormant (0 favor).";
            public override bool IsCheat => true;

            public override void Run(string[] args)
            {
                Player? player = Player.m_localPlayer;
                if (player == null)
                {
                    Console.instance?.Print("No local player.");
                    return;
                }

                if (args.Length >= 1)
                {
                    if (!DeityDefinition.TryParse(args[0], out DeityId deity))
                    {
                        Console.instance?.Print(Help);
                        return;
                    }

                    FavorEngine.ResetDeity(player, deity);
                    RefreshHubIfOpen();
                    Console.instance?.Print($"[VikingHomage] {deity} reset to Dormant.");
                    return;
                }

                for (int i = 0; i < DeityDefinition.All.Length; i++)
                {
                    FavorEngine.ResetDeity(player, DeityDefinition.All[i].Id);
                }
                RefreshHubIfOpen();
                Console.instance?.Print("[VikingHomage] All 5 deities reset to Dormant.");
            }
        }
    }
}
