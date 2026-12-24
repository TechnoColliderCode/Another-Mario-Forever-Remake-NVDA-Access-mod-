using System.Diagnostics;

namespace AmfrAccess;

internal sealed class AccessMod
{
    private sealed record MenuItem(string Label, int X, int Y, string Panel);

    private static readonly MenuItem[] MainMenuItems =
    {
        new("Start game", 427, 307, ""),
        new("Options", 427, 349, ""),
        new("Quit", 427, 393, ""),
        new("Music", 1121, 41, "Options"),
        new("Sound effects", 1133, 83, "Options"),
        new("Effects", 1134, 126, "Options"),
        new("XScroll", 1140, 173, "Options"),
        new("Framerate", 1167, 223, "Options"),
        new("Controls", 1155, 270, "Options"),
        new("Credits", 1134, 316, "Options"),
        new("Back", 1104, 362, "Options"),
        new("Back", 2139, 430, "Controls"),
    };

    private static readonly MenuItem[] GameOverItems =
    {
        new("Continue", 345, 230, ""),
        new("Go back to lobby", 262, 283, ""),
        new("Quit", 308, 338, ""),
    };

    private static readonly Dictionary<int, (int X, int Y)[]> MapStages = new()
    {
        [7] = new[] { (112, 184), (244, 327), (419, 156), (600, 196) },
        [8] = new[] { (49, 224), (296, 224), (561, 202), (889, 213), (1281, 213) },
        [9] = new[] { (53, 226), (665, 226), (1114, 203), (1663, 225) },
        [10] = new[] { (113, 262), (663, 261), (1305, 260), (1666, 298) },
        [11] = new[] { (115, 283), (639, 283), (1180, 283) },
        [12] = new[] { (105, 283), (615, 283), (1452, 283), (1706, 283) },
        [13] = new[] { (62, 243), (602, 243), (969, 220), (1699, 271) },
        [14] = new[] { (112, 263), (225, 263), (507, 263), (624, 263) },
        [15] = new[] { (146, 348), (768, 348), (1685, 348), (2787, 348) },
        [16] = new[] { (55, 257), (168, 257), (393, 240), (548, 240), (768, 236), (918, 211), (1699, 271) },
    };

    private const int FrameMainMenu = 3;
    private const int FrameGameOver = 101;

    private readonly GameMemory _mem = new();
    private readonly Speaker _speaker = new();
    private readonly HotKeys _hotkeys = new();

    private volatile bool _running = true;
    private bool _autoAnnounce = true;
    private bool _autoScan;
    private bool _debug;

    private GameSnapshot? _lastSnapshot;
    private string _lastAnnouncement = "";

    private int _lastFrame = -1;
    private int _lastLives = -1;
    private int _lastTimer = -1;
    private int _lastBossHp = -1;
    private int _lastMapStage = -1;
    private string _lastMainSelection = "";
    private readonly Dictionary<int, string> _selectorLabels = new();
    private DateTime _lastAutoScan = DateTime.MinValue;
    private string _lastAutoScanText = "";
    private DateTime _lastAttachAttempt = DateTime.MinValue;

    public void Run()
    {
        Console.OutputEncoding = System.Text.Encoding.UTF8;
        Console.WriteLine("AMFR Access - NVDA accessibility mod for Another Mario Forever Remake v1.0.1");
        Console.WriteLine("Hotkeys: F1 status, F2 scan ahead, F3 auto announcements, F4 auto scan, F5 HUD,");
        Console.WriteLine("         F6 progress, F7 debug, F8 silence, F9 repeat, F10 exit");
        Console.WriteLine("Waiting for Another Mario Forever Remake...");

        _hotkeys.Start();

        while (_running)
        {
            while (_hotkeys.Pressed.TryDequeue(out int id))
                HandleHotKey(id);

            if (!_mem.IsAttached)
            {
                if ((DateTime.UtcNow - _lastAttachAttempt).TotalMilliseconds >= 1000)
                {
                    _lastAttachAttempt = DateTime.UtcNow;
                    if (_mem.Attach())
                    {
                        _lastFrame = -1;
                        _lastSnapshot = null;
                        Console.WriteLine($"Attached to game process {_mem.ProcessId}. Frames: {_mem.FrameCount}, build: {_mem.Build}, FPS: {_mem.Fps}.");
                        Announce("AMFR Access ready.");
                    }
                }
                Thread.Sleep(50);
                continue;
            }

            GameSnapshot? snap = _mem.Poll();
            if (snap == null)
            {
                if (!IsGameRunning())
                {
                    Console.WriteLine("Game closed.");
                    Announce("Game closed.");
                    _mem.Detach();
                    _lastFrame = -1;
                    _lastSnapshot = null;
                }
                Thread.Sleep(50);
                continue;
            }

            _lastSnapshot = snap;
            ProcessSnapshot(snap);
            Thread.Sleep(50);
        }

        _hotkeys.Dispose();
        _mem.Dispose();
    }

    private static bool IsGameRunning()
    {
        try
        {
            return Process.GetProcessesByName("Another Mario Forever Remake").Length > 0;
        }
        catch
        {
            return false;
        }
    }

    private void Announce(string text, bool interrupt = true)
    {
        _lastAnnouncement = text;
        _speaker.Announce(text, interrupt);
    }

    private void ProcessSnapshot(GameSnapshot snap)
    {
        if (snap.FrameIndex != _lastFrame)
        {
            _lastFrame = snap.FrameIndex;
            OnFrameChanged(snap);
        }

        if (snap.FrameIndex == FrameMainMenu)
            ProcessMainMenu(snap);
        else if (snap.FrameIndex == FrameGameOver)
            ProcessGameOver(snap);
        else if (MapStages.ContainsKey(snap.FrameIndex))
            ProcessMap(snap);
        else if (IsLevelFrame(snap))
            ProcessLevel(snap);
    }

    private void OnFrameChanged(GameSnapshot snap)
    {
        _lastLives = -1;
        _lastTimer = -1;
        _lastBossHp = -1;
        _lastMapStage = -1;
        _lastMainSelection = "";
        _selectorLabels.Clear();
        _lastAutoScanText = "";

        string name = FrameName(snap.FrameIndex);
        if (_debug)
            Console.WriteLine($"[debug] frame {snap.FrameIndex}: {name}, objects: {snap.Objects.Count}, level width: {snap.LevelWidth}");

        string? friendly = DescribeFrame(name);
        if (friendly == null)
            return;

        if (snap.FrameIndex == FrameMainMenu)
        {
            string? sel = FindMainMenuSelection(snap);
            Announce(sel != null ? $"Main menu. {sel}." : "Main menu.");
            return;
        }

        if (snap.FrameIndex == FrameGameOver)
        {
            string? sel = FindGameOverSelection(snap);
            Announce(sel != null ? $"Game over. {sel}." : "Game over.");
            return;
        }

        if (IsLevelFrame(snap))
        {
            int lives = FindCounter(snap, "计数器-命数 Lives");
            if (lives >= 0)
                Announce($"{friendly}. {lives} {(lives == 1 ? "life" : "lives")}.");
            else
                Announce(friendly + ".");
            return;
        }

        Announce(friendly + ".");
    }

    private static string FrameName(int index)
    {
        if (index >= 0 && index < GameData.FrameNames.Length)
            return GameData.FrameNames[index];
        return "Frame " + index;
    }

    private static string? DescribeFrame(string name)
    {
        switch (name)
        {
            case "Loader":
            case "Logos":
            case "LogoTransitionToMenu":
            case "FadeInTransition":
            case "GameOverTransition":
                return null;
            case "Main Menu":
                return "Main menu";
            case "Game Over":
                return "Game over";
            case "Credits":
                return "Credits";
            case "Demo Ended":
                return "Demo ended";
            case "WorldCompleted":
                return "World completed";
            case "Lobby":
                return "Lobby";
            case "IntroCut":
            case "Intro - part 1":
                return "Intro";
            case "Lost Map Title":
                return "Lost map title";
            case "Lost Map Map":
                return "Lost map";
            case "MinixTitle":
                return "Minix title";
            case "MarioMinix - Game":
                return "Minix game";
            case "MinixEnd":
                return "Minix end";
            case "ExecutablingTst":
                return "Bonus level";
            case "StarmanRunning":
                return "Starman running";
            case "Funny Tanks":
                return "Funny Tanks";
            case "Koopa Troopa Liberation":
                return "Koopa Troopa Liberation";
            case "Goomba Party":
                return "Goomba Party";
            case "Koppa The Devastator":
                return "Koppa The Devastator";
            case "MELevel":
                return "ME level";
            case "LevTemplate":
                return "Level template";
            case "LevTemplate - Human Lab":
                return "Human Lab template";
            case "CutsceneTemp":
                return "Cutscene";
            case "RII-1":
                return "RII 1";
            case "RII-2 - Konnich HQ":
                return "RII 2, Konnich HQ";
        }

        if (name.StartsWith("World ") && name.EndsWith(" Map"))
            return name;
        if (name.StartsWith("World ") && name.EndsWith(" Transition"))
            return name.Substring(0, name.Length - " Transition".Length);
        if (name.Contains("Cut"))
            return "Cutscene";
        if (name.StartsWith("HumanLab-"))
            return "Human Lab " + name.Substring("HumanLab-".Length);
        if (name.StartsWith("World of Stupidity-"))
            return "World of Stupidity " + name.Substring("World of Stupidity-".Length);
        if (name.StartsWith("World "))
            return name;
        return name;
    }

    private static bool IsLevelFrame(GameSnapshot snap)
    {
        bool hasMario = false;
        bool hasLives = false;
        foreach (GameObject o in snap.Objects)
        {
            if (o.Destroyed)
                continue;
            if (o.Name == "玩家 Player")
                hasMario = true;
            else if (o.Name == "计数器-命数 Lives")
                hasLives = true;
        }
        return hasMario && (hasLives || FrameName(snap.FrameIndex) == "MarioMinix - Game");
    }

    private static GameObject? FindMario(GameSnapshot snap)
    {
        foreach (GameObject o in snap.Objects)
        {
            if (o.Destroyed)
                continue;
            if (o.Name == "玩家 Player" && (o.X != 0 || o.Y != 0))
                return o;
        }
        return null;
    }

    private static int FindCounter(GameSnapshot snap, string name)
    {
        int fallback = -1;
        foreach (GameObject o in snap.Objects)
        {
            if (o.Destroyed || !o.IsSystem || o.Name != name)
                continue;
            int value = o.ValueType == 2 ? (int)Math.Round(o.DoubleValue) : o.IntValue;
            if (o.Visible)
                return value;
            if (fallback < 0)
                fallback = value;
        }
        return fallback;
    }

    private static string? FindMainMenuSelection(GameSnapshot snap)
    {
        foreach (GameObject o in snap.Objects)
        {
            if (o.Destroyed || o.Name != "选项选择 Choosing Selection" || (o.X == 0 && o.Y == 0))
                continue;
            MenuItem? item = MatchMenuItem(MainMenuItems, o.X, o.Y);
            if (item != null && item.Panel == "")
                return item.Label;
        }
        return null;
    }

    private static string? FindGameOverSelection(GameSnapshot snap)
    {
        foreach (GameObject o in snap.Objects)
        {
            if (o.Destroyed || o.Name != "Selector" || (o.X == 0 && o.Y == 0))
                continue;
            MenuItem? item = MatchMenuItem(GameOverItems, o.X, o.Y);
            if (item != null)
                return item.Label;
        }
        return null;
    }

    private static MenuItem? MatchMenuItem(MenuItem[] items, int x, int y)
    {
        MenuItem? best = null;
        int bestDist = int.MaxValue;
        foreach (MenuItem item in items)
        {
            int dx = Math.Abs(item.X - x);
            int dy = Math.Abs(item.Y - y);
            if (dx > 250 || dy > 120)
                continue;
            int dist = dx * dx + dy * dy;
            if (dist < bestDist)
            {
                bestDist = dist;
                best = item;
            }
        }
        return best;
    }

    private void ProcessMainMenu(GameSnapshot snap)
    {
        foreach (GameObject o in snap.Objects)
        {
            if (o.Destroyed || o.Name != "选项选择 Choosing Selection" || (o.X == 0 && o.Y == 0))
                continue;

            MenuItem? item = MatchMenuItem(MainMenuItems, o.X, o.Y);
            if (item == null)
                continue;

            string label = item.Panel.Length > 0 ? $"{item.Panel}: {item.Label}" : item.Label;
            if (item.Panel == "")
                _lastMainSelection = item.Label;

            if (!_selectorLabels.TryGetValue(o.Number, out string? previous))
            {
                _selectorLabels[o.Number] = label;
                continue;
            }
            if (previous != label)
            {
                _selectorLabels[o.Number] = label;
                Announce(label);
            }
        }
    }

    private void ProcessGameOver(GameSnapshot snap)
    {
        foreach (GameObject o in snap.Objects)
        {
            if (o.Destroyed || o.Name != "Selector" || (o.X == 0 && o.Y == 0))
                continue;

            MenuItem? item = MatchMenuItem(GameOverItems, o.X, o.Y);
            if (item == null)
                continue;

            string label = item.Label;
            if (!_selectorLabels.TryGetValue(o.Number, out string? previous))
            {
                _selectorLabels[o.Number] = label;
                continue;
            }
            if (previous != label)
            {
                _selectorLabels[o.Number] = label;
                Announce(label);
            }
        }
    }

    private void ProcessMap(GameSnapshot snap)
    {
        if (!MapStages.TryGetValue(snap.FrameIndex, out (int X, int Y)[]? stages))
            return;

        GameObject? anchor = null;
        foreach (GameObject o in snap.Objects)
        {
            if (o.Destroyed || o.Name != "玩家锚 Anchor" || (o.X == 0 && o.Y == 0))
                continue;
            anchor = o;
            break;
        }
        if (anchor == null)
            return;

        int best = -1;
        int bestDist = int.MaxValue;
        for (int i = 0; i < stages.Length; i++)
        {
            int dx = stages[i].X - anchor.X;
            int dy = stages[i].Y - anchor.Y;
            int dist = dx * dx + dy * dy;
            if (dist < bestDist)
            {
                bestDist = dist;
                best = i;
            }
        }

        if (best >= 0 && bestDist <= 80 * 80 && best != _lastMapStage)
        {
            _lastMapStage = best;
            Announce($"Stage {best + 1}.");
        }
    }

    private void ProcessLevel(GameSnapshot snap)
    {
        GameObject? mario = FindMario(snap);
        if (mario == null)
            return;

        int lives = FindCounter(snap, "计数器-命数 Lives");
        if (lives >= 0)
        {
            if (_lastLives >= 0 && lives < _lastLives && _autoAnnounce)
            {
                if (lives <= 0)
                    Announce("No lives left.");
                else
                    Announce($"Life lost. {lives} {(lives == 1 ? "life" : "lives")} left.");
            }
            _lastLives = lives;
        }

        int timer = FindCounter(snap, "计数器-时间 Timer");
        if (timer >= 0)
        {
            if (_lastTimer >= 0 && timer < _lastTimer && _autoAnnounce && IsTimerWarning(timer))
                Announce($"Time {timer}.");
            _lastTimer = timer;
        }

        int bossHp = FindCounter(snap, "Boss血条 BossHP");
        if (bossHp >= 0)
        {
            if (bossHp > 0 && _lastBossHp <= 0 && _autoAnnounce)
                Announce("Boss fight.");
            _lastBossHp = bossHp;
        }

        if (_autoScan && (DateTime.UtcNow - _lastAutoScan).TotalSeconds >= 2.5)
        {
            _lastAutoScan = DateTime.UtcNow;
            ScanAhead(snap, mario, 350, 1, auto: true);
        }
    }

    private static bool IsTimerWarning(int t)
    {
        return t is 100 or 50 or 30 or 20 or 10 or 5 or 4 or 3 or 2 or 1;
    }

    private void ScanAhead(GameSnapshot snap, GameObject mario, int radius, int maxItems, bool auto)
    {
        var found = new List<(int Dist, int Dy, string Text)>();
        foreach (GameObject o in snap.Objects)
        {
            if (o.Destroyed || (o.X == 0 && o.Y == 0))
                continue;
            if (o.Name == "玩家 Player")
                continue;

            (string Category, string Label)? info = Classify(o.Name);
            if (info == null)
                continue;

            int dx = o.X - mario.X;
            int dy = o.Y - mario.Y;
            if (dx < -radius || dx > radius || Math.Abs(dy) > 500)
                continue;

            if (auto)
            {
                if (info.Value.Category != "threat")
                    continue;
                if (dx < -32 || dx > radius)
                    continue;
            }

            int tiles = (int)Math.Round(Math.Abs(dx) / 32.0);
            string horizontal = dx >= 0 ? "ahead" : "behind";
            string vertical = "";
            if (dy < -64)
                vertical = ", above";
            else if (dy > 64)
                vertical = ", below";

            string text = tiles <= 0
                ? $"{info.Value.Label}, here{vertical}"
                : $"{info.Value.Label}, {tiles} {(tiles == 1 ? "tile" : "tiles")} {horizontal}{vertical}";
            found.Add((Math.Abs(dx), Math.Abs(dy), text));
        }

        if (found.Count == 0)
        {
            if (!auto)
                Announce("Nothing nearby.");
            return;
        }

        found.Sort((a, b) => a.Dist != b.Dist ? a.Dist.CompareTo(b.Dist) : a.Dy.CompareTo(b.Dy));
        var parts = new List<string>();
        for (int i = 0; i < found.Count && i < maxItems; i++)
            parts.Add(found[i].Text);

        string result = string.Join("; ", parts);
        if (auto)
        {
            if (result == _lastAutoScanText)
                return;
            _lastAutoScanText = result;
            Announce(result);
        }
        else
        {
            Announce("Nearby: " + result + ".");
        }
    }

    private static (string Category, string Label)? Classify(string name)
    {
        // Enemies and hazards.
        if (name.StartsWith("板栗仔"))
            return name.Contains("尸体") ? null : ("threat", "Goomba");
        if (name.StartsWith("乌龟-绿"))
            return name.Contains("尸体") ? null : ("threat", name.Contains("壳") ? "Green Koopa shell" : "Green Koopa");
        if (name.StartsWith("乌龟-红"))
            return name.Contains("尸体") ? null : ("threat", name.Contains("壳") ? "Red Koopa shell" : "Red Koopa");
        if (name.StartsWith("乌龟-蓝"))
            return name.Contains("尸体") ? null : ("threat", name.Contains("壳") ? "Blue Koopa shell" : "Blue Koopa");
        if (name.StartsWith("乌龟-黄"))
            return name.Contains("尸体") ? null : ("threat", name.Contains("壳") ? "Yellow Koopa shell" : "Yellow Koopa");
        if (name.StartsWith("乌龟-紫"))
            return name.Contains("尸体") ? null : ("threat", name.Contains("壳") ? "Purple Koopa shell" : "Purple Koopa");
        if (name.StartsWith("乌龟-白-骷髅"))
            return name.Contains("尸体") ? null : ("threat", "Dry Bones");
        if (name.StartsWith("铁壳龟"))
            return name.Contains("尸体") ? null : ("threat", name.Contains("壳") ? "Buzzy Beetle shell" : "Buzzy Beetle");
        if (name.StartsWith("武器龟"))
            return name.Contains("尸体") || name.Contains("边界") ? null : ("threat", "Hammer Bro");
        if (name.StartsWith("食人花"))
            return ("threat", "Piranha Plant");
        if (name.StartsWith("刺猬"))
            return name.Contains("尸体") ? null : ("threat", "Spiny");
        if (name == "库巴 Bowser")
            return ("threat", "Bowser");
        if (name == "库巴火焰 Flame")
            return ("threat", "Bowser flame");
        if (name == "库巴火球 Volcano Ball")
            return ("threat", "Bowser fireball");
        if (name.StartsWith("炮弹-"))
            return ("threat", "Bullet Bill");
        if (name == "岩浆球 Lavaball")
            return ("threat", "Lava ball");
        if (name == "火球-敌人 Enemy")
            return ("threat", "Enemy fireball");
        if (name == "锤子-敌人 Enemy" || name == "银锤-敌人Enemy")
            return ("threat", "Enemy hammer");
        if (name == "冰球-敌人 Enemy")
            return ("threat", "Enemy ice ball");
        if (name == "甜菜-敌人 Enemy")
            return ("threat", "Enemy beet");
        if (name == "火球-喷吐 Spat")
            return ("threat", "Fire breath");
        if (name == "烈火球-Blazeball")
            return ("threat", "Blaze ball");
        if (name == "压顶刺 CeiSpk")
            return ("threat", "Ceiling spikes");
        if (name == "WallSpikeL" || name == "WallSpikeR")
            return ("threat", "Wall spikes");
        if (name == "triggerSpikes")
            return ("threat", "Spikes");
        if (name is "岩浆1" or "岩浆2" or "岩浆3" or "岩浆流" or "岩浆-涨起 Raising" or "岩浆-Boss战用 BossBattle")
            return ("threat", "Lava");
        if (name == "火球-火棍 Firebar" || name == "轨道-火棍 Firebar")
            return ("threat", "Fire bar");
        if (name == "轨道-探照灯-花瓣 Flower")
            return ("threat", "Flower");
        if (name == "方块-珊瑚-红-电 Elec")
            return ("threat", "Electricity");
        if (name == "蘑菇-毒 Posionous")
            return ("threat", "Poison Mushroom");

        // Items.
        if (name == "金币 Coin")
            return ("item", "Coin");
        if (name == "蘑菇-红 Red")
            return ("item", "Super Mushroom");
        if (name == "蘑菇-绿 1UP")
            return ("item", "1-Up Mushroom");
        if (name == "能力花-火球 Fire")
            return ("item", "Fire Flower");
        if (name == "能力花-冰球 Ice")
            return ("item", "Ice Flower");
        if (name == "绿果 GreenLui")
            return ("item", "Green Lui");
        if (name == "红果 RedLui")
            return ("item", "Red Lui");
        if (name == "甜菜 Beet")
            return ("item", "Beet");
        if (name == "能力装-锤子 HamSuit")
            return ("item", "Hammer Suit");
        if (name == "无敌星 Star")
            return ("item", "Starman");
        if (name == "奖励砖-问号 Question")
            return ("item", "Question block");
        if (name == "奖励砖-隐藏-无限 InfInv")
            return ("item", "Hidden block");
        if (name == "奖励砖-隐藏-第一命 InvOnce")
            return ("item", "Hidden 1-Up block");
        if (name == "奖励砖-砖块变金砖 CoinBrick")
            return ("item", "Coin brick");
        if (name == "弹簧-红 Red" || name == "弹簧-绿 Green")
            return ("item", "Spring");

        // Goals and navigation.
        if (name == "中途点 Checkpoint")
            return ("goal", "Checkpoint");
        if (name == "终点-杆 Stick")
            return ("goal", "Goal pole");
        if (name == "终点-检测器 Detector")
            return ("goal", "Goal");
        if (name == "终点-门 Gate")
            return ("goal", "Goal gate");
        if (name == "传送入口*-终点 Goal")
            return ("goal", "Goal");
        if (name == "传送入口*-跳转 Goto")
            return ("goal", "Warp");
        if (name.StartsWith("水管入口-"))
            return ("goal", "Pipe entrance");
        if (name.StartsWith("水管出口-"))
            return ("goal", "Pipe exit");
        if (name.StartsWith("WarpBlock"))
            return ("goal", "Warp block");

        return null;
    }

    private void HandleHotKey(int id)
    {
        switch (id)
        {
            case 1:
                AnnounceStatus();
                break;
            case 2:
                if (_lastSnapshot != null)
                {
                    GameObject? mario = FindMario(_lastSnapshot);
                    if (mario != null)
                        ScanAhead(_lastSnapshot, mario, 700, 6, auto: false);
                    else
                        Announce("No player found.");
                }
                break;
            case 3:
                _autoAnnounce = !_autoAnnounce;
                Announce(_autoAnnounce ? "Automatic announcements on." : "Automatic announcements off.");
                break;
            case 4:
                _autoScan = !_autoScan;
                _lastAutoScanText = "";
                Announce(_autoScan ? "Automatic scan on." : "Automatic scan off.");
                break;
            case 5:
                AnnounceHud();
                break;
            case 6:
                AnnounceProgress();
                break;
            case 7:
                _debug = !_debug;
                Announce(_debug ? "Debug on." : "Debug off.");
                break;
            case 8:
                _speaker.Silence();
                break;
            case 9:
                if (_lastAnnouncement.Length > 0)
                    Announce(_lastAnnouncement);
                break;
            case 10:
                Announce("AMFR Access closing.");
                _running = false;
                break;
        }
    }

    private void AnnounceStatus()
    {
        if (_lastSnapshot == null)
        {
            Announce("Not attached to the game.");
            return;
        }

        GameSnapshot snap = _lastSnapshot;
        string name = FrameName(snap.FrameIndex);

        if (snap.FrameIndex == FrameMainMenu)
        {
            Announce(_lastMainSelection.Length > 0 ? $"Main menu. {_lastMainSelection}." : "Main menu.");
            return;
        }
        if (snap.FrameIndex == FrameGameOver)
        {
            Announce("Game over.");
            return;
        }
        if (MapStages.ContainsKey(snap.FrameIndex))
        {
            string stage = _lastMapStage >= 0 ? $" Stage {_lastMapStage + 1}." : "";
            Announce($"{DescribeFrame(name) ?? name}.{stage}");
            return;
        }
        if (IsLevelFrame(snap))
        {
            var parts = new List<string> { DescribeFrame(name) ?? name };
            int lives = FindCounter(snap, "计数器-命数 Lives");
            int coins = FindCounter(snap, "计数器-金币数 Coins");
            int timer = FindCounter(snap, "计数器-时间 Timer");
            int score = FindCounter(snap, "计数器-分数 Scores");
            if (lives >= 0) parts.Add($"{lives} {(lives == 1 ? "life" : "lives")}");
            if (coins >= 0) parts.Add($"{coins} coins");
            if (timer >= 0) parts.Add($"time {timer}");
            if (score >= 0) parts.Add($"score {score}");
            Announce(string.Join(". ", parts) + ".");
            return;
        }

        Announce((DescribeFrame(name) ?? name) + ".");
    }

    private void AnnounceHud()
    {
        if (_lastSnapshot == null)
        {
            Announce("Not attached to the game.");
            return;
        }

        GameSnapshot snap = _lastSnapshot;
        var parts = new List<string>();
        int lives = FindCounter(snap, "计数器-命数 Lives");
        int coins = FindCounter(snap, "计数器-金币数 Coins");
        int timer = FindCounter(snap, "计数器-时间 Timer");
        int score = FindCounter(snap, "计数器-分数 Scores");
        int world = FindCounter(snap, "WorldCounter");
        int level = FindCounter(snap, "LevelCounter");
        if (world >= 0 && level >= 0) parts.Add($"World {world}-{level}");
        if (lives >= 0) parts.Add($"lives {lives}");
        if (coins >= 0) parts.Add($"coins {coins}");
        if (timer >= 0) parts.Add($"time {timer}");
        if (score >= 0) parts.Add($"score {score}");
        Announce(parts.Count > 0 ? string.Join(", ", parts) + "." : "No HUD data found.");
    }

    private void AnnounceProgress()
    {
        if (_lastSnapshot == null)
        {
            Announce("Not attached to the game.");
            return;
        }

        GameObject? mario = FindMario(_lastSnapshot);
        if (mario == null)
        {
            Announce("No player found.");
            return;
        }

        int width = _lastSnapshot.LevelWidth;
        if (width <= 0)
        {
            Announce($"Position {mario.X}.");
            return;
        }

        int percent = Math.Clamp((int)Math.Round(mario.X * 100.0 / width), 0, 100);
        Announce($"Position {mario.X} of {width} pixels. {percent} percent.");
    }
}
