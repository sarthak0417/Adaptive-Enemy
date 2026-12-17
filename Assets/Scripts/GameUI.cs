using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using TMPro;

/// <summary>
/// Builds the whole game UI from code, matching the approved 2D previews:
///  Main menu (Play / Instructions / Quit), Instructions (two columns),
///  symmetrical HUD with round pips and a pause button,
///  Pause (Resume / Restart / Instructions), Match end (Play again / Main menu).
/// Fonts: put Cinzel and Inter .ttf files in Assets/Resources/Fonts (see README);
/// if they are missing the default TextMeshPro font is used.
/// </summary>
public class GameUI : MonoBehaviour
{
    // ---------------------------------------------------------------- palette
    public static readonly Color Gold   = Hex("#E0B25A");
    public static readonly Color Cream  = Hex("#ECE6DA");
    public static readonly Color Muted  = Hex("#A9A294");
    public static readonly Color Green  = Hex("#4FBF7A");
    public static readonly Color Red    = Hex("#D9534F");
    public static readonly Color Blue   = Hex("#8FB7FF");
    static readonly Color ScreenBg      = Hex("#0C0E13");
    static readonly Color BtnFill       = Hex("#1D212B");
    static readonly Color BtnBorder     = Hex("#3A3F4C");
    static readonly Color BarBack       = Hex("#05060A");
    static readonly Color Soft          = Hex("#C9C2B4");                   // secondary text on dark plates
    static readonly Color Amber         = Hex("#E8A33D");                   // low-health warning
    static readonly Color PipEmpty      = Hex("#2A2E38");
    static readonly Color PlateCol      = new Color(0.047f, 0.055f, 0.075f, 0.8f);
    static readonly Color Dim           = new Color(0.02f, 0.024f, 0.035f, 0.8f);

    // ------------------------------------------------------------------ fonts
    static TMP_FontAsset titleFont, bodyFont;
    static bool fontsLoaded;

    GameManager gm;
    GameObject hud, mainMenu, instructions, pauseMenu, matchMenu, aiPanel, setup;

    // Match setup choices
    int setupRounds = 3, setupArena = 0;
    bool setupAdaptive = true;
    readonly List<GameButton> roundButtons = new List<GameButton>();
    readonly List<GameButton> arenaButtons = new List<GameButton>();
    readonly List<GameButton> modeButtons = new List<GameButton>();
    TextMeshProUGUI roundsHint, modeHint;
    static readonly int[] RoundOptions = { 1, 3, 5, 7 };

    public bool SetupOpen => setup != null && setup.activeSelf;

    RectTransform playerFill, enemyFill;
    TextMeshProUGUI menuAiStatus;
    TMP_InputField nameField;
    TextMeshProUGUI playerHpText, enemyHpText, roundText, scoreText, aiDetail;
    TextMeshProUGUI message, popup;
    TextMeshProUGUI matchTitle, matchScore, matchAi, matchLog, enemyName;
    Image messageBand;
    readonly List<Image> pips = new List<Image>();

    float messageTimer, popupTimer;

    public bool InstructionsOpen => instructions != null && instructions.activeSelf;

    // ================================================================ build

    public void Build(GameManager manager)
    {
        gm = manager;
        LoadFonts();

        GameObject canvasGO = new GameObject("GameUI Canvas", typeof(RectTransform));
        Canvas canvas = canvasGO.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 50;
        CanvasScaler scaler = canvasGO.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.matchWidthOrHeight = 0.5f;
        canvasGO.AddComponent<GraphicRaycaster>();
        Transform root = canvasGO.transform;

        BuildHUD(root);
        BuildMainMenu(root);
        BuildPauseMenu(root);
        BuildMatchMenu(root);
        BuildSetup(root);
        BuildInstructions(root);   // last = drawn on top (also opens over the pause menu)
    }

    static void LoadFonts()
    {
        if (fontsLoaded) return;
        fontsLoaded = true;
        titleFont = MakeFont("Fonts/Cinzel");
        bodyFont = MakeFont("Fonts/Inter");
    }

    static TMP_FontAsset MakeFont(string resourcePath)
    {
        Font f = Resources.Load<Font>(resourcePath);
        if (f == null) return null;   // fall back to the TMP default font
        TMP_FontAsset asset = TMP_FontAsset.CreateFontAsset(f);
        return asset;
    }

    // ------------------------------------------------------------------ HUD

    void BuildHUD(Transform root)
    {
        hud = Stretch(NewUI("HUD", root));

        // Every HUD group sits on a dark translucent plate, so text stays readable
        // on any background (light floor, sky, bright effects). Colour coding:
        // green = player, red = enemy, gold = shared info / AI.

        // Left: player plate
        RectTransform left = Plate(hud.transform, "Player", new Vector2(0, 1), new Vector2(48, -40), new Vector2(700, 150), Green);
        Title(Box(left, "Name", new Vector2(0, 1), new Vector2(26, -20), new Vector2(648, 36)), "PLAYER", 26, TextAlignmentOptions.TopLeft, Cream);
        playerFill = Bar(left, new Vector2(26, -64), Green, false);
        playerHpText = Body(Box(left, "HP", new Vector2(0, 1), new Vector2(26, -104), new Vector2(648, 30)),
                            "100 / 100", 22, TextAlignmentOptions.TopLeft, Soft);


        // Right: enemy plate (mirrored)
        RectTransform right = Plate(hud.transform, "Enemy", new Vector2(1, 1), new Vector2(-48, -40), new Vector2(700, 150), Red);
        enemyName = Title(Box(right, "Name", new Vector2(1, 1), new Vector2(-26, -20), new Vector2(648, 36)), "ENEMY", 26, TextAlignmentOptions.TopRight, Cream);
        enemyFill = Bar(right, new Vector2(-26, -64), Red, true);
        enemyHpText = Body(Box(right, "HP", new Vector2(1, 1), new Vector2(-26, -104), new Vector2(648, 30)),
                           "100 / 100", 22, TextAlignmentOptions.TopRight, Soft);

        // Centre plate: round, score, pips
        RectTransform centre = Plate(hud.transform, "Centre", new Vector2(0.5f, 1), new Vector2(0, -40), new Vector2(300, 180), Gold);
        roundText = Title(Box(centre, "Round", new Vector2(0.5f, 1), new Vector2(0, -20), new Vector2(300, 34)),
                          "ROUND 1", 22, TextAlignmentOptions.Top, Cream);
        scoreText = Title(Box(centre, "Score", new Vector2(0.5f, 1), new Vector2(0, -52), new Vector2(300, 70)),
                          "0 : 0", 56, TextAlignmentOptions.Top, Gold);

        for (int i = 0; i < GameManager.MaxRounds; i++)
        {
            RectTransform pr = Box(centre, "Pip", new Vector2(0.5f, 1), new Vector2(0, -138), new Vector2(14, 14));
            Image pip = pr.gameObject.AddComponent<Image>();
            pip.raycastTarget = false;
            Outline o = pr.gameObject.AddComponent<Outline>();
            o.effectColor = Soft;
            o.effectDistance = new Vector2(1.5f, 1.5f);
            pips.Add(pip);
        }

        RectTransform pause = Box(hud.transform, "PauseButton", new Vector2(0.5f, 1), new Vector2(0, -236), new Vector2(60, 60));
        GameButton pb = MakeButton(pause, "II", 24, false, () => gm.SetPaused(true));
        pb.label.characterSpacing = 0f;

        // Centre messages (outlined so they read over anything)
        RectTransform band = Box(hud.transform, "MessageBand", new Vector2(0.5f, 0.5f), new Vector2(0, 80), new Vector2(2600, 170));
        messageBand = band.gameObject.AddComponent<Image>();
        messageBand.raycastTarget = false;
        message = Title(band, "", 110, TextAlignmentOptions.Center, Cream);
        Outlined(message, 0.18f);

        RectTransform popPlate = Box(hud.transform, "Popup", new Vector2(0.5f, 0.5f), new Vector2(0, -90), new Vector2(1000, 64));
        popup = Title(popPlate, "", 36, TextAlignmentOptions.Center, Gold);
        Outlined(popup, 0.22f);

        // Optional AI detail panel (Tab) for demos / viva
        RectTransform panel = Box(hud.transform, "AIPanel", new Vector2(0, 0), new Vector2(80, 90), new Vector2(760, 170));
        aiPanel = panel.gameObject;
        Image bg = aiPanel.AddComponent<Image>();
        bg.color = Dim;
        bg.raycastTarget = false;
        aiDetail = Body(Box(panel, "T", new Vector2(0, 1), new Vector2(20, -16), new Vector2(720, 150)),
                        "", 20, TextAlignmentOptions.TopLeft, Cream);
        aiPanel.SetActive(false);

        hud.SetActive(false);
    }

    RectTransform Bar(RectTransform parent, Vector2 pos, Color fillColor, bool rightToLeft)
    {
        Vector2 anchor = new Vector2(rightToLeft ? 1 : 0, 1);
        RectTransform back = Box(parent, "Bar", anchor, pos, new Vector2(648, 30));
        Image bg = back.gameObject.AddComponent<Image>();
        bg.color = BarBack;
        bg.raycastTarget = false;
        Outline o = back.gameObject.AddComponent<Outline>();
        o.effectColor = BtnBorder;
        o.effectDistance = new Vector2(1.5f, 1.5f);

        RectTransform fill = NewUI("Fill", back).GetComponent<RectTransform>();
        fill.anchorMin = Vector2.zero;
        fill.anchorMax = Vector2.one;
        fill.pivot = new Vector2(rightToLeft ? 1 : 0, 0.5f);
        fill.offsetMin = new Vector2(2, 2);
        fill.offsetMax = new Vector2(-2, -2);
        Image img = fill.gameObject.AddComponent<Image>();
        img.color = fillColor;
        img.raycastTarget = false;
        return fill;
    }

    // ---------------------------------------------------------------- menus

    void BuildMainMenu(Transform root)
    {
        mainMenu = FullPanel(root, "MainMenu", ScreenBg);
        RectTransform col = Box(mainMenu.transform, "Column", new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1200, 760));
        Title(Line(col, 250, 120), "ADAPTIVE ENEMY", 96, TextAlignmentOptions.Center, Gold).fontStyle = FontStyles.Bold;
        Body(Line(col, 160, 50), "An enemy that learns how you fight", 30, TextAlignmentOptions.Center, Muted);
        // Login / profile (SRS 3.1): the name identifies the player's long-term AI profile.
        nameField = NameField(col, 90);
        MenuButton(col, -10, "PLAY", true, ShowSetup);
        MenuButton(col, -110, "INSTRUCTIONS", false, () => ShowInstructions(true));
        MenuButton(col, -210, "QUIT", false, gm.QuitGame);
        menuAiStatus = Body(Line(col, -300, 40), "", 20, TextAlignmentOptions.Center, Muted);
    }


    void BuildSetup(Transform root)
    {
        setup = FullPanel(root, "MatchSetup", ScreenBg);
        RectTransform col = Box(setup.transform, "Column", new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1500, 900));
        Title(Line(col, 380, 70), "MATCH SETUP", 54, TextAlignmentOptions.Center, Gold);

        // Rounds
        Title(Line(col, 290, 36), "ROUNDS", 24, TextAlignmentOptions.Center, Soft);
        for (int i = 0; i < RoundOptions.Length; i++)
        {
            int r = RoundOptions[i];
            RectTransform b = Box(col, "Rounds" + r, new Vector2(0.5f, 0.5f), new Vector2((i - 1.5f) * 130f, 225), new Vector2(110, 70));
            roundButtons.Add(MakeButton(b, r.ToString(), 32, false, () => { setupRounds = r; gm.SetRounds(r); RefreshSetup(); }));
        }
        roundsHint = Body(Line(col, 165, 34), "", 22, TextAlignmentOptions.Center, Muted);

        // Arenas
        Title(Line(col, 100, 36), "ARENA", 24, TextAlignmentOptions.Center, Soft);
        for (int i = 0; i < gm.ArenaCount; i++)
        {
            int a = i;
            RectTransform b = Box(col, "Arena" + i, new Vector2(0.5f, 0.5f), new Vector2((i - 1.5f) * 330f, 10), new Vector2(300, 120));
            GameButton ab = MakeButton(b, gm.ArenaName(i).ToUpperInvariant(), 24, false, () => { setupArena = a; RefreshSetup(); });
            ab.label.characterSpacing = 4f;
            arenaButtons.Add(ab);
        }

        // Enemy type (needed for the Adaptive vs Classic evaluation)
        Title(Line(col, -100, 36), "ENEMY", 24, TextAlignmentOptions.Center, Soft);
        string a1 = gm.blindModeLabels ? "OPPONENT A" : "ADAPTIVE";
        string a2 = gm.blindModeLabels ? "OPPONENT B" : "CLASSIC";
        modeButtons.Add(MakeButton(Box(col, "Adaptive", new Vector2(0.5f, 0.5f), new Vector2(-150, -165), new Vector2(280, 70)), a1, 26, false,
            () => { setupAdaptive = true; RefreshSetup(); }));
        modeButtons.Add(MakeButton(Box(col, "Classic", new Vector2(0.5f, 0.5f), new Vector2(150, -165), new Vector2(280, 70)), a2, 26, false,
            () => { setupAdaptive = false; RefreshSetup(); }));
        modeHint = Body(Line(col, -225, 34), "", 22, TextAlignmentOptions.Center, Muted);

        // Back / Start
        MakeButton(Box(col, "Back", new Vector2(0.5f, 0.5f), new Vector2(-170, -330), new Vector2(300, 76)), "BACK", 28, false, CloseSetup);
        MakeButton(Box(col, "Start", new Vector2(0.5f, 0.5f), new Vector2(170, -330), new Vector2(300, 76)), "START", 28, true,
            () => gm.StartMatch(setupArena, gm.TotalRounds, setupAdaptive));

        setup.SetActive(false);
    }

    void RefreshSetup()
    {
        for (int i = 0; i < roundButtons.Count; i++) roundButtons[i].SetSelected(RoundOptions[i] == setupRounds);
        for (int i = 0; i < arenaButtons.Count; i++) arenaButtons[i].SetSelected(i == setupArena);
        modeButtons[0].SetSelected(setupAdaptive);
        modeButtons[1].SetSelected(!setupAdaptive);
        int need = (setupRounds + 1) / 2;
        roundsHint.text = setupRounds == 1 ? "Single round" : "Best of " + setupRounds + "  ·  first to " + need + " wins";
        modeHint.text = gm.blindModeLabels ? "" : setupAdaptive ? "Learns and counters your style" : "Fixed tactics (baseline for comparison)";
    }

    public void ShowSetup()
    {
        setupArena = gm.SelectedArena;
        setupRounds = gm.TotalRounds;
        setupAdaptive = gm.EnemyIsAdaptive;
        mainMenu.SetActive(false);
        matchMenu.SetActive(false);
        setup.SetActive(true);
        RefreshSetup();
        ClearSelection();
    }

    public void CloseSetup()
    {
        setup.SetActive(false);
        if (!hud.activeSelf) mainMenu.SetActive(true);
        ClearSelection();
    }

    void BuildInstructions(Transform root)
    {
        instructions = FullPanel(root, "Instructions", new Color(ScreenBg.r, ScreenBg.g, ScreenBg.b, 0.96f));
        RectTransform col = Box(instructions.transform, "Column", new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1400, 900));

        Title(Line(col, 360, 70), "INSTRUCTIONS", 54, TextAlignmentOptions.Center, Gold);

        string controls =
            "•  W A S D  —  move\n" +
            "•  Mouse  —  look around\n" +
            "•  Left click  —  light attack\n" +
            "•  Right click  —  heavy attack\n" +
            "•  Hold E  —  block (tap just before a hit = parry)\n" +
            "•  Space  —  dodge (hold a direction)\n" +
            "•  M  music   ·   F1  AI diagnostics\n" +
            "•  Esc  —  pause";
        string rules =
            "•  Win more than half the rounds\n" +
            "•  The enemy only fights inside its zone\n" +
            "•  Block cuts damage, heavy attacks break it\n" +
            "•  Parry stuns the enemy, dodging avoids damage\n" +
            "•  Repeat a pattern 3 times and the enemy\n   predicts and counters it\n" +
            "•  Win an arena: it remembers you. Lose: it resets";

        RectTransform leftCol = Box(col, "Controls", new Vector2(0.5f, 0.5f), new Vector2(-330, 20), new Vector2(560, 560));
        Title(Box(leftCol, "H", new Vector2(0, 1), Vector2.zero, new Vector2(560, 40)), "CONTROLS", 28, TextAlignmentOptions.TopLeft, Gold);
        TextMeshProUGUI c = Body(Box(leftCol, "B", new Vector2(0, 1), new Vector2(0, -56), new Vector2(560, 480)),
                                 controls, 28, TextAlignmentOptions.TopLeft, Cream);
        c.lineSpacing = 28f;

        RectTransform rightCol = Box(col, "Rules", new Vector2(0.5f, 0.5f), new Vector2(330, 20), new Vector2(560, 560));
        Title(Box(rightCol, "H", new Vector2(0, 1), Vector2.zero, new Vector2(560, 40)), "RULES", 28, TextAlignmentOptions.TopLeft, Gold);
        TextMeshProUGUI r = Body(Box(rightCol, "B", new Vector2(0, 1), new Vector2(0, -56), new Vector2(560, 480)),
                                 rules, 28, TextAlignmentOptions.TopLeft, Cream);
        r.lineSpacing = 28f;

        MenuButton(col, -330, "BACK", false, CloseInstructions);
        Body(Line(col, -395, 30), "or press Esc", 20, TextAlignmentOptions.Center, Muted);

        instructions.SetActive(false);
    }

    void BuildPauseMenu(Transform root)
    {
        pauseMenu = FullPanel(root, "PauseMenu", Dim);
        RectTransform col = Box(pauseMenu.transform, "Column", new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(900, 760));
        Title(Line(col, 260, 90), "PAUSED", 76, TextAlignmentOptions.Center, Cream);
        Body(Line(col, 190, 40), "Press Esc to resume", 24, TextAlignmentOptions.Center, Soft);
        MenuButton(col, 90, "RESUME", true, () => gm.SetPaused(false));
        MenuButton(col, -10, "RESTART", false, gm.StartMatch);
        MenuButton(col, -110, "INSTRUCTIONS", false, () => ShowInstructions(false));
        MenuButton(col, -210, "QUIT", false, gm.QuitGame);
        pauseMenu.SetActive(false);
    }

    void BuildMatchMenu(Transform root)
    {
        matchMenu = FullPanel(root, "MatchOver", new Color(ScreenBg.r, ScreenBg.g, ScreenBg.b, 0.9f));
        RectTransform col = Box(matchMenu.transform, "Column", new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1300, 760));
        matchTitle = Title(Line(col, 250, 130), "VICTORY", 120, TextAlignmentOptions.Center, Gold);
        matchTitle.fontStyle = FontStyles.Bold;
        matchScore = Title(Line(col, 150, 56), "YOU 2 : 1 ENEMY", 40, TextAlignmentOptions.Center, Cream);
        matchAi = Body(Line(col, 85, 50), "", 26, TextAlignmentOptions.Center, Muted);
        MenuButton(col, -30, "PLAY AGAIN", true, gm.StartMatch);
        MenuButton(col, -125, "CHANGE ARENA", false, ShowSetup);
        MenuButton(col, -220, "MAIN MENU", false, gm.ShowMainMenu);
        matchLog = Body(Line(col, -300, 40), "", 18, TextAlignmentOptions.Center, Muted);
        matchMenu.SetActive(false);
    }

    // ================================================================= show

    public void ShowMainMenu()
    {
        setup.SetActive(false);
        hud.SetActive(false);
        pauseMenu.SetActive(false);
        matchMenu.SetActive(false);
        instructions.SetActive(false);
        mainMenu.SetActive(true);
        ClearSelection();
    }

    public void ShowHUD()
    {
        setup.SetActive(false);
        if (enemyName != null) enemyName.text = gm.ModeLabel.ToUpperInvariant();
        mainMenu.SetActive(false);
        pauseMenu.SetActive(false);
        matchMenu.SetActive(false);
        instructions.SetActive(false);
        hud.SetActive(true);
        ClearSelection();
    }

    public void ShowPause(bool show)
    {
        pauseMenu.SetActive(show);
        if (!show) instructions.SetActive(false);
        ClearSelection();
    }

    /// <summary>Opens instructions over the main menu or over the pause menu.</summary>
    public void ShowInstructions(bool fromMainMenu)
    {
        instructions.SetActive(true);
        ClearSelection();
    }

    /// <summary>Back / Esc: returns to whatever was underneath (main menu or pause menu).</summary>
    public void CloseInstructions()
    {
        instructions.SetActive(false);
        ClearSelection();
    }

    public void ShowMatchOver(bool playerWon, AdaptiveBrain brain)
    {
        matchTitle.text = playerWon ? "VICTORY" : "DEFEAT";
        matchTitle.color = playerWon ? Gold : Red;
        matchScore.text = $"YOU {gm.PlayerScore} : {gm.EnemyScore} ENEMY";
        matchLog.text = gm.writeEvaluationLogs && gm.LogFilePath != null ? "Round data saved to: " + gm.LogFilePath : "";
        matchAi.text = brain != null && gm.EnemyIsAdaptive
            ? $"Your style: {brain.PlayerStyle()}   ·   Enemy adapted: {brain.EnemyCounter()}"
            : gm.EnemyIsAdaptive ? "" : "Classic enemy (no AI)";
        AdaptivePredictor p = gm.Predictor;
        if (gm.EnemyIsAdaptive && p != null && p.Scored > 0)
            matchAi.text += $"\nThe enemy predicted your next move {100f * p.Correct / p.Scored:0}% of the time (guessing = 12.5%)" +
                            (p.TrustedScored > 0 ? $", {100f * p.TrustedCorrect / p.TrustedScored:0}% when it acted on a habit" : "");
        hud.SetActive(false);
        matchMenu.SetActive(true);
        ClearSelection();
    }

    public void ShowMessage(string text, float duration)
    {
        message.text = text;
        messageTimer = duration;
    }

    void Popup(string text, Color c)
    {
        popup.text = text;
        popup.color = c;
        popupTimer = 0.75f;
    }

    public void OnPlayerDamaged(bool blocked, bool heavy)
    {
        if (blocked) Popup(heavy ? "GUARD BROKEN" : "BLOCKED", heavy ? Red : Green);
    }

    public void OnPlayerDodged() => Popup("DODGED", Green);

    public void OnPlayerParried() => Popup("PARRY!  ENEMY STAGGERED", Gold);

    /// <summary>True while the player is typing in a text field (so hotkeys like M / F1 are ignored).</summary>
    public static bool TypingInField
    {
        get
        {
            GameObject sel = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
            TMP_InputField f = sel != null ? sel.GetComponent<TMP_InputField>() : null;
            return f != null && f.isFocused;
        }
    }

    public void OnEnemyDamaged(bool blocked, bool heavy)
    {
        if (blocked) Popup(heavy ? "GUARD BREAK!" : "ENEMY BLOCKED", heavy ? Gold : Red);
        else if (heavy) Popup("HEAVY HIT!", Gold);
    }

    static void ClearSelection()
    {
        if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
    }

    // =============================================================== update

    void Update()
    {
        if (gm == null) return;
        if (mainMenu.activeSelf && menuAiStatus != null)
        {
            AdaptivePredictor p = gm.Predictor;
            menuAiStatus.text = p == null ? "AI pipeline off" : "AI: " + p.Status;
            if (nameField != null && !nameField.isFocused && p != null && nameField.text != p.Username)
                nameField.text = p.Username;
        }
        if (!hud.activeSelf) return;
        float dt = Time.unscaledDeltaTime;



        UpdateBar(gm.playerHealth, playerFill, playerHpText, Green);
        UpdateBar(gm.enemyHealth, enemyFill, enemyHpText, Red);

        int total = gm.TotalRounds;
        roundText.text = "ROUND " + gm.RoundNumber + " / " + total;
        for (int i = 0; i < pips.Count; i++)
        {
            bool show = i < total;
            if (pips[i].gameObject.activeSelf != show) pips[i].gameObject.SetActive(show);
            ((RectTransform)pips[i].transform).anchoredPosition = new Vector2((i - (total - 1) * 0.5f) * 24f, -138);
        }
        scoreText.text = gm.PlayerScore + " : " + gm.EnemyScore;

        IReadOnlyList<bool> results = gm.RoundResults;
        for (int i = 0; i < pips.Count; i++)
        {
            if (i < results.Count) pips[i].color = results[i] ? Green : Red;
            else pips[i].color = PipEmpty;
        }

        EnemyCombat ec = gm.enemy != null ? gm.enemy.GetComponent<EnemyCombat>() : null;
        if (ec != null)
        {
            if (aiPanel.activeSelf) aiDetail.text = ec.brain.DebugSummary();
        }

        if (!gm.EnemyIsAdaptive && aiPanel.activeSelf) aiPanel.SetActive(false);   // AI info: Adaptive only
        if (Input.GetKeyDown(KeyCode.Tab) && !gm.IsPaused && gm.EnemyIsAdaptive)
            aiPanel.SetActive(!aiPanel.activeSelf);

        messageTimer -= dt;
        float a = Mathf.Clamp01(messageTimer / 0.25f);
        message.alpha = a;
        messageBand.color = new Color(0, 0, 0, 0.45f * a);

        popupTimer -= dt;
        popup.alpha = Mathf.Clamp01(popupTimer / 0.2f);
    }

    static void UpdateBar(Health h, RectTransform fill, TextMeshProUGUI label, Color baseColor)
    {
        if (h == null) return;
        float pct = Mathf.Clamp01(h.GetHealthPercent());
        fill.localScale = new Vector3(pct, 1f, 1f);
        // Below 30% the bar warms toward amber as a warning.
        Image img = fill.GetComponent<Image>();
        if (img != null) img.color = pct < 0.3f ? Color.Lerp(Amber, baseColor, pct / 0.3f) : baseColor;
        label.text = Mathf.CeilToInt(h.GetCurrentHealth()) + " / " + Mathf.RoundToInt(h.maxHealth);
    }

    // ============================================================= builders

    static Color Hex(string hex)
    {
        ColorUtility.TryParseHtmlString(hex, out Color c);
        return c;
    }

    static GameObject NewUI(string name, Transform parent)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        return go;
    }

    static GameObject Stretch(GameObject go)
    {
        RectTransform r = go.GetComponent<RectTransform>();
        r.anchorMin = Vector2.zero;
        r.anchorMax = Vector2.one;
        r.offsetMin = r.offsetMax = Vector2.zero;
        return go;
    }

    static RectTransform Box(Transform parent, string name, Vector2 anchor, Vector2 pos, Vector2 size)
    {
        RectTransform r = NewUI(name, parent).GetComponent<RectTransform>();
        r.anchorMin = r.anchorMax = anchor;
        r.pivot = anchor;
        r.anchoredPosition = pos;
        r.sizeDelta = size;
        return r;
    }

    /// <summary>Dark translucent plate with a thin border and a coloured accent strip on top.</summary>
    static RectTransform Plate(Transform parent, string name, Vector2 anchor, Vector2 pos, Vector2 size, Color accent)
    {
        RectTransform r = Box(parent, name, anchor, pos, size);
        Image img = r.gameObject.AddComponent<Image>();
        img.color = PlateCol;
        img.raycastTarget = false;
        Outline o = r.gameObject.AddComponent<Outline>();
        o.effectColor = new Color(BtnBorder.r, BtnBorder.g, BtnBorder.b, 0.9f);
        o.effectDistance = new Vector2(1.5f, 1.5f);

        if (accent.a > 0f)
        {
            RectTransform strip = NewUI("Accent", r).GetComponent<RectTransform>();
            strip.anchorMin = new Vector2(0, 1);
            strip.anchorMax = new Vector2(1, 1);
            strip.pivot = new Vector2(0.5f, 1);
            strip.sizeDelta = new Vector2(0, 4);
            strip.anchoredPosition = Vector2.zero;
            Image s = strip.gameObject.AddComponent<Image>();
            s.color = accent;
            s.raycastTarget = false;
        }
        return r;
    }

    /// <summary>Dark outline around big text so it reads over any background.</summary>
    static void Outlined(TextMeshProUGUI t, float width)
    {
        t.outlineWidth = width;
        t.outlineColor = new Color32(5, 6, 10, 255);
    }

    /// <summary>A full-width row inside a centred column, at height y.</summary>
    static RectTransform Line(RectTransform col, float y, float height)
    {
        return Box(col, "Line", new Vector2(0.5f, 0.5f), new Vector2(0, y), new Vector2(col.sizeDelta.x, height));
    }

    static GameObject FullPanel(Transform parent, string name, Color c)
    {
        GameObject go = Stretch(NewUI(name, parent));
        go.AddComponent<Image>().color = c;
        return go;
    }

    static TextMeshProUGUI MakeText(Transform parent, string text, float size, TextAlignmentOptions align,
                                    Color color, TMP_FontAsset font, float spacing)
    {
        GameObject go = Stretch(NewUI("Text", parent));
        TextMeshProUGUI t = go.AddComponent<TextMeshProUGUI>();
        if (font != null) t.font = font;
        t.text = text;
        t.fontSize = size;
        t.alignment = align;
        t.color = color;
        t.characterSpacing = spacing;
        t.raycastTarget = false;
        return t;
    }

    /// <summary>Title typography: Cinzel, letter-spaced, caps.</summary>
    static TextMeshProUGUI Title(Transform parent, string text, float size, TextAlignmentOptions align, Color color)
    {
        TextMeshProUGUI t = MakeText(parent, text, size, align, color, titleFont, 12f);
        if (titleFont == null) t.fontStyle = FontStyles.Bold;
        return t;
    }

    /// <summary>Body typography: Inter, normal spacing.</summary>
    static TextMeshProUGUI Body(Transform parent, string text, float size, TextAlignmentOptions align, Color color)
    {
        return MakeText(parent, text, size, align, color, bodyFont, 0f);
    }

    TMP_InputField NameField(RectTransform col, float y)
    {
        RectTransform r = Box(col, "NameField", new Vector2(0.5f, 0.5f), new Vector2(0, y), new Vector2(440, 64));
        r.gameObject.SetActive(false);                       // configure before OnEnable runs
        Image bg = r.gameObject.AddComponent<Image>();
        bg.color = BtnFill;
        Outline o = r.gameObject.AddComponent<Outline>();
        o.effectColor = BtnBorder;
        o.effectDistance = new Vector2(2f, 2f);

        RectTransform area = NewUI("Text Area", r).GetComponent<RectTransform>();
        area.anchorMin = Vector2.zero;
        area.anchorMax = Vector2.one;
        area.offsetMin = new Vector2(16, 6);
        area.offsetMax = new Vector2(-16, -6);
        area.gameObject.AddComponent<RectMask2D>();

        TextMeshProUGUI placeholder = MakeText(area, "Enter your name", 26, TextAlignmentOptions.Center, Muted, bodyFont, 0f);
        placeholder.fontStyle = FontStyles.Italic;
        TextMeshProUGUI text = MakeText(area, "", 26, TextAlignmentOptions.Center, Cream, bodyFont, 0f);

        TMP_InputField f = r.gameObject.AddComponent<TMP_InputField>();
        f.textViewport = area;
        f.textComponent = text;
        f.placeholder = placeholder;
        f.targetGraphic = bg;
        f.characterLimit = 24;
        f.pointSize = 26;
        if (bodyFont != null) f.fontAsset = bodyFont;
        f.text = gm.Predictor != null ? gm.Predictor.Username : "Player";
        f.onEndEdit.AddListener(v => { if (gm.Predictor != null) gm.Predictor.SetUsername(v); });
        r.gameObject.SetActive(true);
        return f;
    }

    static void MenuButton(RectTransform col, float y, string label, bool primary, UnityAction onClick)
    {
        RectTransform r = Box(col, label, new Vector2(0.5f, 0.5f), new Vector2(0, y), new Vector2(440, 76));
        MakeButton(r, label, 28, primary, onClick);
    }

    static GameButton MakeButton(RectTransform r, string label, float size, bool primary, UnityAction onClick)
    {
        Image img = r.gameObject.AddComponent<Image>();
        img.color = primary ? Gold : BtnFill;

        Outline outline = r.gameObject.AddComponent<Outline>();
        outline.effectColor = primary ? Gold : BtnBorder;
        outline.effectDistance = new Vector2(2f, 2f);

        Button b = r.gameObject.AddComponent<Button>();
        b.targetGraphic = img;
        b.transition = Selectable.Transition.None;   // GameButton handles visuals
        b.onClick.AddListener(onClick);

        TextMeshProUGUI t = Title(r, label, size, TextAlignmentOptions.Center, primary ? Hex("#1A1408") : Cream);

        GameButton gb = r.gameObject.AddComponent<GameButton>();
        gb.Init(img, outline, t, primary);
        return gb;
    }
}

/// <summary>Hover / press visuals for menu buttons (gold border + gold text on hover).</summary>
public class GameButton : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerDownHandler, IPointerUpHandler
{
    public TextMeshProUGUI label;
    Image fill;
    Outline outline;
    bool primary, hover;

    static readonly Color Gold = new Color(0.878f, 0.698f, 0.353f);
    static readonly Color GoldHover = new Color(0.94f, 0.77f, 0.42f);
    static readonly Color Fill = new Color(0.114f, 0.129f, 0.169f);
    static readonly Color Border = new Color(0.227f, 0.247f, 0.298f);
    static readonly Color TextCol = new Color(0.925f, 0.902f, 0.855f);
    static readonly Color DarkText = new Color(0.102f, 0.078f, 0.031f);

    /// <summary>Selected options are drawn like the primary (gold) button.</summary>
    public void SetSelected(bool selected)
    {
        primary = selected;
        Apply();
    }

    public void Init(Image f, Outline o, TextMeshProUGUI t, bool isPrimary)
    {
        fill = f; outline = o; label = t; primary = isPrimary;
        Apply();
    }

    void OnDisable() { hover = false; Apply(); transform.localScale = Vector3.one; }

    public void OnPointerEnter(PointerEventData e) { hover = true; Apply(); }
    public void OnPointerExit(PointerEventData e) { hover = false; Apply(); transform.localScale = Vector3.one; }
    public void OnPointerDown(PointerEventData e) { transform.localScale = Vector3.one * 0.97f; Sfx.Play(SfxType.Click, 0.6f); }
    public void OnPointerUp(PointerEventData e) { transform.localScale = Vector3.one; }

    void Apply()
    {
        if (fill == null) return;
        if (primary)
        {
            fill.color = hover ? GoldHover : Gold;
            outline.effectColor = fill.color;
            label.color = DarkText;
        }
        else
        {
            fill.color = Fill;
            outline.effectColor = hover ? Gold : Border;
            label.color = hover ? Gold : TextCol;
        }
    }
}
