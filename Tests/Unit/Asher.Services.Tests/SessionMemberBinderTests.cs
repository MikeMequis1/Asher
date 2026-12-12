using Asher.Patching.SessionState;
using Microsoft.Xna.Framework;

namespace Microsoft.Xna.Framework
{
    public class GameTime
    {
    }
}

namespace Dust
{
    public class Game1
    {
        public enum GameModes
        {
            MainMenu,
            Game,
            Menu,
            WorldMap,
            Quit,
            UpSell,
            Startup,
            CreditsScroll
        }

        public static GameModes gameMode = GameModes.Game;
        public static MapClasses.Map map = new();
        public static EventManager events = new();
        public static Stats stats = new();
        public static HUD.HUD hud = new();
        public static HUD.Menu menu = new();
        public static CharClasses.Character[] character = { new() };
        public static Quests.QuestManager questManager = new();

        public void Update(GameTime gameTime)
        {
        }

        public void Dispose()
        {
        }

        public void Dispose(bool disposing)
        {
        }
    }

    public class EventManager
    {
        public int currentEvent = 10;
        public int curSideEvent = -1;
        public bool anyEvent;
        public string regionDisplayName = "Region";
    }

    public class Stats
    {
        public int LEVEL = 5;
        public int XP = 100;
        public int nextLevelXP = 200;
        public int skillPoints = 1;
        public int Gold = 50;
        public float Completion = 25f;
        public float gameClock = 120f;
        public int playerLifeState;
    }
}

namespace Dust.MapClasses
{
    public class Map
    {
        public string path = "map01";
        public string regionName = "forest";
    }
}

namespace Dust.CharClasses
{
    public class Character
    {
        public int HP = 30;
        public int MaxHP = 60;
        public float LifeBarPercent = 0.5f;
    }
}

namespace Dust.HUD
{
    public enum InventoryState
    {
        None,
        Character
    }

    public enum DialogueState
    {
        Inactive,
        Loading,
        Active
    }

    public enum MenuMode
    {
        None,
        Help
    }

    public class HUD
    {
        public bool isPaused;
        public InventoryState inventoryState;
        public DialogueState dialogueState;
    }

    public class Menu
    {
        public MenuMode menuMode;
    }
}

namespace Dust.Quests
{
    public class QuestManager
    {
        public System.Collections.Generic.List<object> activeQuest = new() { new object() };
        public System.Collections.Generic.List<object> completedQuest = new();
    }
}

namespace Asher.Services.Tests
{
    public class SessionMemberBinderTests
    {
        [Fact]
        public void Resolves_all_members_by_name_and_signature()
        {
            var binder = SessionMemberBinder.Bind(typeof(Dust.Game1));

            Assert.True(binder.IsUsable);
            Assert.Empty(binder.MissingRequired);
            Assert.Empty(binder.MissingOptional);
            Assert.NotNull(binder.UpdateMethod);
            Assert.NotNull(binder.DisposeMethod);
            Assert.Equal("Dust.Game1", binder.Game1Type!.FullName);
        }

        [Fact]
        public void Missing_required_members_are_reported()
        {
            var binder = SessionMemberBinder.Bind(typeof(BrokenGame1));

            Assert.False(binder.IsUsable);
            Assert.Contains("Dust.Game1.Update(GameTime)", binder.MissingRequired);
            Assert.Contains("Dust.Game1.gameMode", binder.MissingRequired);
        }

        [Fact]
        public void Wrong_optional_field_type_is_reported_not_thrown()
        {
            var binder = SessionMemberBinder.Bind(typeof(WrongMapGame1));

            Assert.True(binder.IsUsable);
            Assert.Null(binder.MapField);
            Assert.Contains("Dust.Game1.map", binder.MissingOptional);
        }

        [Fact]
        public void Reader_reads_fake_game_members()
        {
            Dust.Game1.gameMode = Dust.Game1.GameModes.Game;
            Dust.Game1.map = new Dust.MapClasses.Map { path = "forest01", regionName = "forest" };
            Dust.Game1.events = new Dust.EventManager { regionDisplayName = "Denham", currentEvent = 42 };
            Dust.Game1.stats = new Dust.Stats { LEVEL = 7, Gold = 99, Completion = 33f, gameClock = 60f };
            Dust.Game1.hud = new Dust.HUD.HUD { isPaused = true };
            Dust.Game1.menu = new Dust.HUD.Menu();
            Dust.Game1.character = new[] { new Dust.CharClasses.Character { HP = 10, MaxHP = 20 } };
            Dust.Game1.questManager = new Dust.Quests.QuestManager();

            var binder = SessionMemberBinder.Bind(typeof(Dust.Game1));
            var raw = new ReflectionSessionStateReader(binder).Read();

            Assert.NotNull(raw);
            Assert.Equal(1, raw!.GameMode);
            Assert.Equal("forest01", raw.MapPath);
            Assert.Equal("forest", raw.RegionName);
            Assert.Equal("Denham", raw.RegionDisplayName);
            Assert.Equal(10, raw.CurrentHealth);
            Assert.Equal(20, raw.MaximumHealth);
            Assert.Equal(7, raw.Level);
            Assert.Equal(99, raw.Gold);
            Assert.Equal(33f, raw.Completion);
            Assert.Equal(60, raw.SavePlayTimeSeconds);
            Assert.True(raw.IsPaused);
            Assert.Equal(42, raw.CurrentEvent);
            Assert.Equal(1, raw.ActiveQuestCount);
            Assert.Equal(0, raw.CompletedQuestCount);
        }

        public class BrokenGame1
        {
        }

        public class WrongMapGame1
        {
            public static string map = string.Empty;
            public static Dust.Game1.GameModes gameMode = Dust.Game1.GameModes.Game;

            public void Update(Microsoft.Xna.Framework.GameTime time)
            {
            }
        }
    }
}
