using System;
using ProbablyStolenDoctor.UI;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace ProbablyStolenDoctor.Host
{
    /// <summary>Registers the Doctor specialization and the independent practice bedside.</summary>
    public sealed class DoctorMod : IMod
    {
        public const string ModId = "probably_stolen_doctor";
        internal const string ComplicationPerkId = ModId + ".high_risk_caseload";
        internal const string ScenarioId = ModId + ".doctor_preview"; // Preserve the 0.1.0 scenario ID.
        private const string DeskFanSound = "doctor_night_desk_fan";
        private ModLog log;
        private DoctorHost host;

        public void Init(ModManifest manifest)
        {
            log = new ModLog(manifest);
            log.Log("Doctor mod " + manifest.ModVersion + " loaded. Doctor referrals arrive at the shop counter.");
        }

        public void OnEnable()
        {
            DoctorKit.Enable();
            ModHook.OnPaperOpened += DoctorGuideNavigation.Bind;
            ModHook.OnPaperOpened += DoctorGuideNavigation.BindTranslatedLayout;
            ModHook.OnModItemDirectoryInit += DoctorMedicalCrate.Register;
            ModHook.OnCreateTooltipLate += DoctorMedicalCrate.Tooltip;
            ModHook.OnGameLoadedLate += OnShopReady;
            ModHook.OnNewGameStarted += OnNewGameStarted;
            ModHook.OnGoingSleepEarly += OnGoingSleep;
            ModHook.OnGenerateCustomerNormal += OnBeforeRoutineCustomers;
            ModHook.OnGenerateCustomerLate += OnAfterRoutineCustomers;
            ModHook.OnGenerateCustomerVeryLate += OnCustomersGenerated;
            ModHook.OnAfterhourArriveEarly += OnAfterhourChange;
            ModHook.OnAfterhourArriveLate += DoctorNightDesk.PlayArrivalCue;
            ModHook.OnAfterhourLeaveEarly += OnAfterhourChange;
            ModHook.OnModAssetsLoaded += OnAssetsLoaded;
            ModHelper.AddStartingPerk(ModId, ComplicationPerkId, cost: -2, type: StartingPerk.StartingPerkType.NEGATIVE,
                name: () => Texts.T("High-Risk Caseload"),
                description: () => Texts.T("Your patients are twice as likely to develop complications from their illness."),
                iconKey: ModId + ":doctor_complication_perk", incompatiblePerks: null);
            ModHelper.AddStartingScenario(ModId, ScenarioId,
                title: () => Texts.T("Doctor"),
                description: () => Texts.T("You worked nights at Dr. Silva's clinic. Now he's asked you to run one of your own."),
                startWith: new Func<string>[]
                {
                    () => Texts.T("Monitor and AED · 2 full Energy Cells"),
                    () => Texts.T("License plate and bedside rack")
                },
                onStart: null,
                iconKey: ModId + ":doctor_specialization",
                tag: () => Texts.T("Clinic"),
                tagTone: StartingScenario.TagTone.Warning,
                skipIntro: true,
                comingSoon: false);
            EnsureHost();
            DoctorNightDesk.Enable(() => host != null && host.ClinicBusyForTravel,
                (store,day,chart) => host != null && host.TryBookSponsoredShift(store,day,chart));
        }

        public void OnDisable()
        {
            Texts.Invalidate();
            ModHook.OnPaperOpened -= DoctorGuideNavigation.Bind;
            ModHook.OnPaperOpened -= DoctorGuideNavigation.BindTranslatedLayout;
            ModHook.OnGameLoadedLate -= OnShopReady;
            ModHook.OnNewGameStarted -= OnNewGameStarted;
            ModHook.OnGoingSleepEarly -= OnGoingSleep;
            ModHook.OnGenerateCustomerNormal -= OnBeforeRoutineCustomers;
            ModHook.OnGenerateCustomerLate -= OnAfterRoutineCustomers;
            ModHook.OnGenerateCustomerVeryLate -= OnCustomersGenerated;
            ModHook.OnAfterhourArriveEarly -= OnAfterhourChange;
            ModHook.OnAfterhourArriveLate -= DoctorNightDesk.PlayArrivalCue;
            ModHook.OnAfterhourLeaveEarly -= OnAfterhourChange;
            ModHook.OnModAssetsLoaded -= OnAssetsLoaded;
            DoctorNightDesk.Disable();
            DoctorKit.Disable();
            ModHook.OnModItemDirectoryInit -= DoctorMedicalCrate.Register;
            ModHook.OnCreateTooltipLate -= DoctorMedicalCrate.Tooltip;
            DoctorMedicalCrate.Bind(null);
            DoctorJoe.Disable();
            ModHelper.RemoveStartingPerks(ModId);
            ModHelper.RemoveStartingScenarios(ModId);
            if (host != null)
            {
                DoctorBackInput.Active = null;
                try { host.Detach(); }
                finally
                {
                    UnityEngine.Object.Destroy(host.gameObject);
                    host = null;
                }
            }
            host = null;
        }

        private void OnShopReady()
        {
            RegisterLoadedDeskAmbience();
            EnsureHost();
            host.EnterShop(false);
            host.ResumePharmacy();
        }

        private void OnNewGameStarted(string scenarioId)
        {
            RegisterLoadedDeskAmbience();
            EnsureHost();
            host.EnterShop(scenarioId == ScenarioId);
        }

        private void OnGoingSleep() { if (host != null) host.FinishDay(); }
        private void OnBeforeRoutineCustomers(StoreClientManager manager) { host?.RememberBeforeRoutineCustomers(manager); }
        private void OnAfterRoutineCustomers(StoreClientManager manager) { host?.RememberRoutineCustomers(manager); }
        private void OnAfterhourChange(string location) { host?.SuspendClinicForTravel(); }
        private static void OnAssetsLoaded(LoadedMod mod)
        {
            if (mod.Manifest.ID != ModId) return;
            Texts.Invalidate();
            DoctorGuide.RefreshTitles(true);
            DoctorNightDesk.FitStageSprite(mod);
            if (mod.Sounds.TryGetValue(DeskFanSound,out var clip) && clip != null)
                ModHelper.RegisterAfterhourAmbience(DoctorNightDesk.FanAmbience,clip);
        }
        private static void RegisterLoadedDeskAmbience()
        {
            // The sound collection and shop audio player can initialize in either order.
            foreach (var mod in ModLoader.Mods)
            {
                if (mod.Manifest.ID != ModId) continue;
                OnAssetsLoaded(mod);
                return;
            }
        }
        private void OnCustomersGenerated(StoreClientManager manager)
        {
            if (host == null) return;
            host.QueueReferral(manager);
            host.QueuePharmacy(manager);
        }

        private void EnsureHost()
        {
            if (host != null) return;
            var gameObject = new GameObject("Probably Stolen Doctor - Training Host");
            UnityEngine.Object.DontDestroyOnLoad(gameObject);
            host = gameObject.AddComponent<DoctorHost>();
            host.Initialize(log, ModHelper.GetModFolder(ModId));
        }
    }

    /// <summary>Owns only transient UI and lifecycle, never the shop's core screens.</summary>
    public sealed partial class DoctorHost : MonoBehaviour
    {
        private ModLog log;
        private BedsideView bedside;
        private Event playtestPointer;
        public bool BedsideVisible { get { return bedside != null && bedside.Visible; } }
        internal bool ClinicBusyForTravel => bedside != null &&
            (bedside.HasDayOneVisit || bedside.HasSilvaVisit || bedside.HasCriticalDrill || bedside.HasSentinelProcedure);
        internal void SuspendClinicForTravel()
        {
            ReleasePlaytestInput();
            if (bedside != null) bedside.Visible = false;
            SetInputShield(false);
        }
        public bool PlaytestPointerPending { get { return playtestPointer != null; } }
        public void RequestBedsideElements() { if (BedsideVisible) bedside.RequestInspection(); }
        public GameViewElement[] ReadBedsideElements() { return BedsideVisible ? bedside.ReadInspection() : null; }
        public void RenewPlaytestInput() { if (BedsideVisible) bedside.RenewPlaytest(); }
        public void ReleasePlaytestInput() { playtestPointer = null; bedside?.EndPlaytest(); }

        // The optional local playtest mod delivers one game-view event per GUI pass.
        public bool QueueBedsidePointer(EventType kind, Vector2 position)
        {
            if (!BedsideVisible || !(Application.isFocused || bedside.CanAdvancePlaytest) || playtestPointer != null ||
                (kind != EventType.MouseDown && kind != EventType.MouseDrag && kind != EventType.MouseUp)) return false;
            playtestPointer = new Event { type = kind, button = 0, mousePosition = position };
            return true;
        }

        public bool TapBedsideKey(KeyCode key)
        {
            if (!BedsideVisible || !(Application.isFocused || bedside.CanAdvancePlaytest)) return false;
            if (key == KeyCode.Space) return bedside.TapCompression();
            return key == KeyCode.Escape && bedside.TryHandleBack(Time.frameCount);
        }

        public void CancelBedsideReplay()
        {
            playtestPointer = null;
            if (bedside != null) bedside.CancelReplay();
        }
        private bool failed;
        private string modDirectory;
        private GameObject inputShield;
        private bool shopLoaded;
        private float nextChemistryCheck;
        private int shieldUntilFrame = -1;
        private GUIStyle titleLauncherLabel;
        private GUIStyle titleLauncherButton;
        private BedsideTypography titleLauncherTypography;
        private readonly GUIContent titleLauncherCaption = new GUIContent();
        private readonly GUIContent titleLauncherHint = new GUIContent();
        private Font titleLauncherFont;
        private string titleLauncherFontLocale;

        public void Initialize(ModLog logger, string directory)
        {
            log = logger;
            modDirectory = directory;
            SceneManager.activeSceneChanged += OnSceneChanged;
        }

        private void OnSceneChanged(Scene previous, Scene current)
        {
            ReleasePlaytestInput();
            SetInputShield(false);
            shopLoaded = false;
            // The next run supplies its own slot, receipt and admission callback.
            LeaveShop(sceneEnded: true);
            if (bedside != null) bedside.Visible = false;
            RefreshLauncher();
        }

        private void EnsureView()
        {
            if (bedside == null)
            {
                bedside = new BedsideView(modDirectory);
                DoctorBackInput.Active = bedside;
                bedside.OpenInventory = OpenRackInventory;
                bedside.IntakeHint = VacantBedIntakeHint;
                bedside.CalendarPrepNotice = BedsideCalendarPrepNotice;
                bedside.ShopLightsOut = () => CurrentConverterHelper.IsBlackedOut();
                BindDispatchControls();
                bedside.SetShopContext(doctorStore != null);
            }
        }

        public void OpenTraining()
        {
            try
            {
                if (shopLoaded ? AwayFromShop : !TitlePracticeAvailable()) return;
                EnsureView();
                if (!shopLoaded) bedside.OpenTitlePractice();
                else if (doctorStore == null || !OpenBedsideFromSign()) return;
                SetInputShield(bedside.Visible);
                if (log != null) log.Log("Doctor practice: clinic opened (" + (shopLoaded ? "loaded shop" : "title training") + ").");
            }
            catch (Exception error) { ReportFailure(error); }
        }

        private void Update()
        {
            if (failed) return;
            try
            {
                DoctorGuide.RefreshTitles();
                if (shopLoaded && AwayFromShop)
                {
                    SuspendClinicForTravel();
                    UpdateStorefront();
                    if (bedside != null) bedside.Update(0,true);
                    return;
                }
                bool controlHeld = Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl);
                // This native getter only checks static key-capture fields/frame;
                // unlike PlayerStore.Instance it has no lazy gameplay initializer.
                if (controlHeld && !KeyBindHelper.SuppressHotkeys && Input.GetKeyDown(KeyCode.F7) &&
                    (!shopLoaded || (doctorStore != null && (bedside != null && bedside.Visible || StorefrontAvailable()))))
                {
                    if (!BedsideVisible) OpenTraining();
                    else bedside.CloseFromShortcut(Time.frameCount);
                }

                // MainMenuUIController.Instance is a plain backing-field getter.
                // It is safe to observe and clears a stale load flag on return.
                if (shopLoaded && MainMenuUIController.Instance != null && MainMenuUIController.Instance.isActiveAndEnabled)
                {
                    LeaveShop(sceneEnded: true);
                    shopLoaded = false;
                }
                bool inShop = shopLoaded;
                DoctorMedicalCrate.Bind(inShop && EmporiumEntry.Instance != null ? PlayerStore.Instance : null);
                DoctorMedicalCrate.Update(inShop && Time.unscaledTime >= nextChemistryCheck && Time.timeScale > 0f);
                if (inShop) ReconcileJoe();
                // A working Chemist can process clinic crops before enrolling with Joe.
                if (inShop && EmporiumEntry.Instance != null && Time.timeScale > 0f &&
                    Time.unscaledTime >= nextChemistryCheck)
                {
                    // The plate callback and item tooltip handle interaction immediately.
                    // Periodic reconciliation also catches a hot vessel restored from a save.
                    nextChemistryCheck = Time.unscaledTime + 8f;
                    DoctorSupplies.TickChemistry();
                }
                if (inShop && doctorStore != null) HandleCounter();
                UpdateStorefront();

                if (bedside != null)
                {
                    // Title practice has no shop Update to poll the player's Back binding.
                    if (bedside.Visible && KeyBindHelper.GetBackDown()) bedside.TryHandleBack(Time.frameCount);
                    // The title menu may hold Unity timeScale at zero; its virtual
                    // practice patient must still run. Respect actual shop pause.
                    bool hostPaused = inShop && Time.timeScale <= 0f;
                    float elapsed = (Application.isFocused || bedside.CanAdvancePlaytest) && !hostPaused ? Time.unscaledDeltaTime : 0f;
                    bedside.Update(elapsed,hostPaused);
                }
                // Keep the underlying shop from receiving the release that closed the bedside.
                bool atBed = bedside != null && bedside.Visible;
                if (atBed || (inputShield != null && inputShield.activeSelf && Input.GetMouseButton(0)))
                    shieldUntilFrame = Time.frameCount + 1;
                SetInputShield(atBed || Time.frameCount <= shieldUntilFrame);
            }
            catch (Exception error) { ReportFailure(error); }
        }

        private static DoctorHost shieldOwner;
        internal static bool BlocksShopClicks => shieldOwner != null &&
            shieldOwner.inputShield != null && shieldOwner.inputShield.activeSelf;

        private void SetInputShield(bool visible)
        {
            if (visible) shieldOwner = this;
            else if (shieldOwner == this) shieldOwner = null;
            if (inputShield == null && visible)
            {
                inputShield = new GameObject("Doctor training modal input shield", typeof(RectTransform), typeof(Canvas), typeof(GraphicRaycaster));
                inputShield.transform.SetParent(transform, false);
                Canvas canvas = inputShield.GetComponent<Canvas>();
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                canvas.sortingOrder = 32767;
                canvas.overrideSorting = true;
                var surface = new GameObject("Modal hit surface", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
                surface.transform.SetParent(inputShield.transform, false);
                RectTransform rectangle = surface.GetComponent<RectTransform>();
                rectangle.anchorMin = Vector2.zero;
                rectangle.anchorMax = Vector2.one;
                rectangle.offsetMin = Vector2.zero;
                rectangle.offsetMax = Vector2.zero;
                Image image = surface.GetComponent<Image>();
                image.color = Color.clear;
                image.raycastTarget = true;
                surface.GetComponent<CanvasRenderer>().cullTransparentMesh = false;
            }
            if (inputShield != null && inputShield.activeSelf != visible) inputShield.SetActive(visible);
        }

        private void OnGUI()
        {
            if (failed) return;
            try
            {
                if (!BedsideVisible || !(Application.isFocused || bedside.CanAdvancePlaytest)) playtestPointer = null;
                if (playtestPointer != null && Event.current.type == EventType.Repaint)
                {
                    Event next = playtestPointer;
                    playtestPointer = null;
                    bedside.ReplayDuringRepaint(next);
                    return;
                }
                if (bedside != null && bedside.OwnsBack(Time.frameCount)) bedside.OnGUI();
                else if (!shopLoaded && TitlePracticeAvailable()) DrawTitleLauncher();
            }
            catch (Exception error) { ReportFailure(error); }
        }

        private void DrawTitleLauncher()
        {
            // Independent of native manager/prefab initialization. This explicit
            // button is the primary non-destructive title-screen entry point.
            if (titleLauncherLabel == null)
            {
                titleLauncherLabel = new GUIStyle(GUI.skin.label) { fontSize = 15, wordWrap = true };
                titleLauncherButton = new GUIStyle(GUIStyle.none)
                {
                    fontSize = 16, alignment = TextAnchor.MiddleCenter, padding = new RectOffset(6,6,2,2)
                };
                titleLauncherButton.normal.textColor = titleLauncherButton.hover.textColor =
                    titleLauncherButton.active.textColor = new Color(.94f,.94f,.88f,1);
                titleLauncherTypography = new BedsideTypography();
            }
            bool chinese = Texts.Chinese;
            Font nativeSource = BedsideTypography.NativeBodySource(chinese);
            if (Texts.EastAsian && nativeSource == null && titleLauncherFontLocale != Texts.Locale)
            {
                if (titleLauncherFont != null) UnityEngine.Object.Destroy(titleLauncherFont);
                titleLauncherFont = Font.CreateDynamicFontFromOSFont(Texts.Japanese
                    ? new[] { "Noto Sans CJK JP", "Yu Gothic UI", "Meiryo" }
                    : Texts.Korean ? new[] { "Malgun Gothic", "Noto Sans CJK KR", "Apple SD Gothic Neo" }
                    : new[] { "Microsoft YaHei UI", "Microsoft YaHei", "Noto Sans CJK SC", "Arial" }, 16);
                titleLauncherFontLocale = Texts.Locale;
            }
            titleLauncherTypography.FallbackFont = nativeSource ?? (Texts.EastAsian ? titleLauncherFont : GUI.skin.font);
            float width = Mathf.Min(320f, Screen.width - 24f);
            titleLauncherHint.text = Texts.T("Practice patients. Press Ctrl+F7 to reopen.");
            float hintHeight = Mathf.Max(30f, Mathf.Ceil(
                titleLauncherTypography.MeasureHeight(titleLauncherLabel,titleLauncherHint,width-24f,chinese)));
            Rect bounds = new Rect(24f, Mathf.Clamp(Screen.height * 0.18f, 96f, 160f), width, 88f + hintHeight);
            Rect button = new Rect(bounds.x+12f,bounds.y+40f,width-24f,36f);
            Event current = Event.current;
            GUI.Box(bounds, GUIContent.none);
            titleLauncherTypography.Label(new Rect(bounds.x+12f,bounds.y+8f,width-24f,26f),
                Texts.T("Doctor practice"),titleLauncherLabel,chinese,display:false);
            BedsideView.DrawControlFace(button,BedsideView.ControlTone.Navigation,GUI.enabled,current.mousePosition);
            titleLauncherCaption.text = Texts.T("Open clinic");
            if (titleLauncherTypography.Button(button,titleLauncherCaption,titleLauncherButton,chinese,current.mousePosition)) OpenTraining();
            titleLauncherTypography.Label(new Rect(bounds.x+12f,bounds.y+81f,width-24f,hintHeight),
                titleLauncherHint.text,titleLauncherLabel,chinese,display:false);
            if (bounds.Contains(current.mousePosition) && (current.type == EventType.MouseDown || current.type == EventType.MouseUp || current.type == EventType.MouseDrag || current.type == EventType.ScrollWheel)) current.Use();
        }

        private void ReportFailure(Exception error)
        {
            failed = true;
            if (bedside != null) bedside.Visible = false;
            if (DoctorBackInput.Active == bedside) DoctorBackInput.Active = null;
            if (log != null) log.Error("Training panel stopped safely: " + error);
            RefreshLauncher();
            SetInputShield(false);
        }

        private void OnDestroy()
        {
            if (DoctorBackInput.Active == bedside) DoctorBackInput.Active = null;
            SceneManager.activeSceneChanged -= OnSceneChanged;
            RefreshLauncher();
            if (bedside != null) bedside.Dispose();
            if (shieldOwner == this) shieldOwner = null;
            if (inputShield != null) UnityEngine.Object.Destroy(inputShield);
            titleLauncherTypography?.Dispose();
            if (titleLauncherFont != null) UnityEngine.Object.Destroy(titleLauncherFont);
        }
    }
}
