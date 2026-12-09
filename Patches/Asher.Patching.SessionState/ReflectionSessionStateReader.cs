using System;
using System.Collections;
using System.Reflection;

namespace Asher.Patching.SessionState
{
    /// <summary>
    /// Reads the bound game members. Every optional read is isolated: one missing/broken member
    /// yields null instead of failing the whole snapshot.
    /// </summary>
    internal sealed class ReflectionSessionStateReader : ISessionStateReader
    {
        private readonly SessionMemberBinder _binder;

        public ReflectionSessionStateReader(SessionMemberBinder binder)
        {
            _binder = binder;
        }

        public SessionRawState? Read()
        {
            if (_binder.Game1Type == null || _binder.GameModeField == null)
                return null;

            var map = ReadObject(_binder.MapField, null);
            var events = ReadObject(_binder.EventsField, null);
            var stats = ReadObject(_binder.StatsField, null);
            var hud = ReadObject(_binder.HudField, null);
            var menu = ReadObject(_binder.MenuField, null);
            var characters = ReadObject(_binder.CharacterField, null) as Array;
            var character = characters != null && characters.Length > 0
                ? characters.GetValue(0)
                : null;
            var quests = ReadObject(_binder.QuestManagerField, null);

            return new SessionRawState
            {
                GameMode = ReadInt(_binder.GameModeField, null),
                MapPath = ReadString(_binder.MapPathField, map),
                RegionName = ReadString(_binder.MapRegionNameField, map),
                RegionDisplayName = ReadString(_binder.RegionDisplayNameField, events),
                CurrentHealth = ReadInt(_binder.HealthField, character),
                MaximumHealth = ReadInt(_binder.MaxHealthField, character),
                LifeBarPercent = ReadFloat(_binder.LifeBarPercentField, character),
                Level = ReadInt(_binder.LevelField, stats),
                Experience = ReadInt(_binder.ExperienceField, stats),
                ExperienceToNextLevel = ReadInt(_binder.ExperienceToNextLevelField, stats),
                SkillPoints = ReadInt(_binder.SkillPointsField, stats),
                Gold = ReadInt(_binder.GoldField, stats),
                Completion = ReadFloat(_binder.CompletionField, stats),
                SavePlayTimeSeconds = ReadFloat(_binder.GameClockField, stats),
                IsPaused = ReadBool(_binder.IsPausedField, hud),
                InventoryState = ReadInt(_binder.InventoryStateField, hud),
                DialogueState = ReadInt(_binder.DialogueStateField, hud),
                MenuMode = ReadInt(_binder.MenuModeField, menu),
                PlayerLifeState = ReadInt(_binder.PlayerLifeStateField, stats),
                CurrentEvent = ReadInt(_binder.CurrentEventField, events),
                CurrentSideEvent = ReadInt(_binder.CurrentSideEventField, events),
                HasActiveEvent = ReadBool(_binder.AnyEventField, events),
                ActiveQuestCount = ReadCollectionCount(_binder.ActiveQuestField, quests),
                CompletedQuestCount = ReadCollectionCount(_binder.CompletedQuestField, quests)
            };
        }

        private static object? ReadObject(FieldInfo? field, object? instance)
        {
            if (field == null)
                return null;

            try
            {
                return field.GetValue(field.IsStatic ? null : instance);
            }
            catch
            {
                return null;
            }
        }

        private static int? ReadInt(FieldInfo? field, object? instance)
        {
            var value = ReadObject(field, instance);
            if (value == null)
                return null;

            try
            {
                return Convert.ToInt32(value);
            }
            catch
            {
                return null;
            }
        }

        private static float? ReadFloat(FieldInfo? field, object? instance)
        {
            var value = ReadObject(field, instance);
            if (value == null)
                return null;

            try
            {
                return Convert.ToSingle(value);
            }
            catch
            {
                return null;
            }
        }

        private static bool? ReadBool(FieldInfo? field, object? instance)
        {
            var value = ReadObject(field, instance);
            return value is bool flag ? flag : (bool?)null;
        }

        private static string? ReadString(FieldInfo? field, object? instance) =>
            ReadObject(field, instance) as string;

        private static int? ReadCollectionCount(FieldInfo? field, object? instance)
        {
            var value = ReadObject(field, instance);
            return value is ICollection collection ? collection.Count : (int?)null;
        }
    }
}
