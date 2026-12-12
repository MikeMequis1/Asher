using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace Asher.Patching.SessionState
{
    /// <summary>
    /// Resolves the game members by name/signature. Metadata tokens are deliberately not used:
    /// they are build-local and differ between Steam and GOG.
    /// </summary>
    internal sealed class SessionMemberBinder
    {
        private const BindingFlags StaticFlags =
            BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        private const BindingFlags InstanceFlags =
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        public Type? Game1Type { get; private set; }
        public MethodInfo? UpdateMethod { get; private set; }
        public MethodInfo? DisposeMethod { get; private set; }

        public FieldInfo? GameModeField { get; private set; }
        public FieldInfo? MapField { get; private set; }
        public FieldInfo? EventsField { get; private set; }
        public FieldInfo? StatsField { get; private set; }
        public FieldInfo? HudField { get; private set; }
        public FieldInfo? MenuField { get; private set; }
        public FieldInfo? CharacterField { get; private set; }
        public FieldInfo? QuestManagerField { get; private set; }

        public FieldInfo? MapPathField { get; private set; }
        public FieldInfo? MapRegionNameField { get; private set; }
        public FieldInfo? RegionDisplayNameField { get; private set; }

        public FieldInfo? HealthField { get; private set; }
        public FieldInfo? MaxHealthField { get; private set; }
        public FieldInfo? LifeBarPercentField { get; private set; }

        public FieldInfo? LevelField { get; private set; }
        public FieldInfo? ExperienceField { get; private set; }
        public FieldInfo? ExperienceToNextLevelField { get; private set; }
        public FieldInfo? SkillPointsField { get; private set; }
        public FieldInfo? GoldField { get; private set; }
        public FieldInfo? CompletionField { get; private set; }
        public FieldInfo? GameClockField { get; private set; }
        public FieldInfo? PlayerLifeStateField { get; private set; }

        public FieldInfo? IsPausedField { get; private set; }
        public FieldInfo? InventoryStateField { get; private set; }
        public FieldInfo? MenuModeField { get; private set; }
        public FieldInfo? DialogueStateField { get; private set; }

        public FieldInfo? CurrentEventField { get; private set; }
        public FieldInfo? CurrentSideEventField { get; private set; }
        public FieldInfo? AnyEventField { get; private set; }
        public FieldInfo? ActiveQuestField { get; private set; }
        public FieldInfo? CompletedQuestField { get; private set; }

        public IReadOnlyList<string> MissingRequired { get; private set; } = Array.Empty<string>();
        public IReadOnlyList<string> MissingOptional { get; private set; } = Array.Empty<string>();

        public bool IsUsable =>
            Game1Type != null && UpdateMethod != null && GameModeField != null;

        public static SessionMemberBinder Bind(Type? game1Type)
        {
            var binder = new SessionMemberBinder { Game1Type = game1Type };
            if (game1Type == null)
            {
                binder.MissingRequired = new[] { "Dust.Game1" };
                return binder;
            }

            binder.UpdateMethod = FindUpdateMethod(game1Type);
            binder.DisposeMethod = FindDisposeMethod(game1Type);
            binder.GameModeField = StaticField(game1Type, "gameMode");

            if (binder.GameModeField != null && !binder.GameModeField.FieldType.IsEnum)
                binder.GameModeField = null;

            binder.MapField = StaticField(game1Type, "map", "Dust.MapClasses.Map");
            binder.EventsField = StaticField(game1Type, "events", "Dust.EventManager");
            binder.StatsField = StaticField(game1Type, "stats", "Dust.Stats");
            binder.HudField = StaticField(game1Type, "hud", "Dust.HUD.HUD");
            binder.MenuField = StaticField(game1Type, "menu", "Dust.HUD.Menu");
            binder.CharacterField = StaticField(
                game1Type,
                "character",
                "Dust.CharClasses.Character[]");
            binder.QuestManagerField = StaticField(
                game1Type,
                "questManager",
                "Dust.Quests.QuestManager");

            var mapType = binder.MapField?.FieldType;
            binder.MapPathField = InstanceField(mapType, "path", typeof(string).FullName);
            binder.MapRegionNameField = InstanceField(mapType, "regionName", typeof(string).FullName);

            var eventsType = binder.EventsField?.FieldType;
            binder.RegionDisplayNameField = InstanceField(
                eventsType,
                "regionDisplayName",
                typeof(string).FullName);
            binder.CurrentEventField = InstanceField(eventsType, "currentEvent", typeof(int).FullName);
            binder.CurrentSideEventField = InstanceField(
                eventsType,
                "curSideEvent",
                typeof(int).FullName);
            binder.AnyEventField = InstanceField(eventsType, "anyEvent", typeof(bool).FullName);

            var statsType = binder.StatsField?.FieldType;
            binder.LevelField = InstanceField(statsType, "LEVEL", typeof(int).FullName);
            binder.ExperienceField = InstanceField(statsType, "XP", typeof(int).FullName);
            binder.ExperienceToNextLevelField = InstanceField(
                statsType,
                "nextLevelXP",
                typeof(int).FullName);
            binder.SkillPointsField = InstanceField(statsType, "skillPoints", typeof(int).FullName);
            binder.GoldField = InstanceField(statsType, "Gold", typeof(int).FullName);
            binder.CompletionField = InstanceField(statsType, "Completion", typeof(float).FullName);
            binder.GameClockField = InstanceField(statsType, "gameClock", typeof(float).FullName);
            binder.PlayerLifeStateField = InstanceField(
                statsType,
                "playerLifeState",
                typeof(int).FullName);

            var characterType = binder.CharacterField?.FieldType.GetElementType();
            binder.HealthField = InstanceField(characterType, "HP", typeof(int).FullName);
            binder.MaxHealthField = InstanceField(characterType, "MaxHP", typeof(int).FullName);
            binder.LifeBarPercentField = InstanceField(
                characterType,
                "LifeBarPercent",
                typeof(float).FullName);

            var hudType = binder.HudField?.FieldType;
            binder.IsPausedField = InstanceField(hudType, "isPaused", typeof(bool).FullName);
            binder.InventoryStateField = InstanceField(
                hudType,
                "inventoryState",
                "Dust.HUD.InventoryState");
            binder.DialogueStateField = InstanceField(
                hudType,
                "dialogueState",
                "Dust.HUD.DialogueState");

            var menuType = binder.MenuField?.FieldType;
            binder.MenuModeField = InstanceField(menuType, "menuMode", "Dust.HUD.MenuMode");

            var questType = binder.QuestManagerField?.FieldType;
            binder.ActiveQuestField = InstanceField(questType, "activeQuest");
            binder.CompletedQuestField = InstanceField(questType, "completedQuest");

            binder.MissingRequired = BuildMissingRequired(binder);
            binder.MissingOptional = BuildMissingOptional(binder);
            return binder;
        }

        private static MethodInfo? FindUpdateMethod(Type game1Type)
        {
            return game1Type
                .GetMethods(InstanceFlags)
                .FirstOrDefault(method =>
                    method.Name == "Update"
                    && method.DeclaringType == game1Type
                    && method.GetParameters().Length == 1
                    && method.GetParameters()[0].ParameterType.FullName
                        == "Microsoft.Xna.Framework.GameTime");
        }

        private static MethodInfo? FindDisposeMethod(Type game1Type)
        {
            var method = game1Type.GetMethod(
                "Dispose",
                InstanceFlags,
                binder: null,
                types: Type.EmptyTypes,
                modifiers: null);
            if (method == null)
                return null;

            var declaringType = method.DeclaringType;
            if (declaringType == null || declaringType == game1Type)
                return method;

            return declaringType.GetMethod(
                       "Dispose",
                       InstanceFlags | BindingFlags.DeclaredOnly,
                       binder: null,
                       types: Type.EmptyTypes,
                       modifiers: null)
                   ?? method;
        }

        private static FieldInfo? StaticField(Type type, string name, string? expectedType = null) =>
            Field(type, name, isStatic: true, expectedType);

        private static FieldInfo? InstanceField(
            Type? type,
            string name,
            string? expectedType = null) =>
            Field(type, name, isStatic: false, expectedType);

        private static FieldInfo? Field(
            Type? type,
            string name,
            bool isStatic,
            string? expectedType)
        {
            if (type == null)
                return null;

            var field = type.GetField(name, isStatic ? StaticFlags : InstanceFlags);
            if (field == null || field.IsStatic != isStatic)
                return null;

            if (expectedType != null && field.FieldType.FullName != expectedType)
                return null;

            return field;
        }

        private static IReadOnlyList<string> BuildMissingRequired(SessionMemberBinder binder)
        {
            var missing = new List<string>();
            if (binder.Game1Type == null) missing.Add("Dust.Game1");
            if (binder.UpdateMethod == null) missing.Add("Dust.Game1.Update(GameTime)");
            if (binder.GameModeField == null) missing.Add("Dust.Game1.gameMode");
            return missing;
        }

        private static IReadOnlyList<string> BuildMissingOptional(SessionMemberBinder binder)
        {
            var missing = new List<string>();
            void Add(string name, object? value)
            {
                if (value == null)
                    missing.Add(name);
            }

            Add("Dust.Game1.map", binder.MapField);
            Add("Dust.Game1.events", binder.EventsField);
            Add("Dust.Game1.stats", binder.StatsField);
            Add("Dust.Game1.hud", binder.HudField);
            Add("Dust.Game1.menu", binder.MenuField);
            Add("Dust.Game1.character", binder.CharacterField);
            Add("Dust.Game1.questManager", binder.QuestManagerField);
            Add("Map.path", binder.MapPathField);
            Add("Map.regionName", binder.MapRegionNameField);
            Add("EventManager.regionDisplayName", binder.RegionDisplayNameField);
            Add("EventManager.currentEvent", binder.CurrentEventField);
            Add("EventManager.curSideEvent", binder.CurrentSideEventField);
            Add("EventManager.anyEvent", binder.AnyEventField);
            Add("Stats.LEVEL", binder.LevelField);
            Add("Stats.XP", binder.ExperienceField);
            Add("Stats.nextLevelXP", binder.ExperienceToNextLevelField);
            Add("Stats.skillPoints", binder.SkillPointsField);
            Add("Stats.Gold", binder.GoldField);
            Add("Stats.Completion", binder.CompletionField);
            Add("Stats.gameClock", binder.GameClockField);
            Add("Stats.playerLifeState", binder.PlayerLifeStateField);
            Add("Character.HP", binder.HealthField);
            Add("Character.MaxHP", binder.MaxHealthField);
            Add("Character.LifeBarPercent", binder.LifeBarPercentField);
            Add("HUD.isPaused", binder.IsPausedField);
            Add("HUD.inventoryState", binder.InventoryStateField);
            Add("HUD.dialogueState", binder.DialogueStateField);
            Add("Menu.menuMode", binder.MenuModeField);
            Add("QuestManager.activeQuest", binder.ActiveQuestField);
            Add("QuestManager.completedQuest", binder.CompletedQuestField);
            return missing;
        }
    }
}
