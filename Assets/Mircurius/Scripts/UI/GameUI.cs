using System;
using System.Collections.Generic;
using System.Linq;
using Mircurius.Core;
using Mircurius.View;
using UnityEngine;
using UnityEngine.UIElements;

namespace Mircurius.UI
{
    public enum TurnPhase { PreRoll, Choose, Moving, PostMove, Skipped, Ai, Over }

    /// <summary>Настройки меню, которые показывает и меняет игрок.</summary>
    public sealed class MenuModel
    {
        public Action OnResume, OnRules, OnNewGame, OnQuit;
        public bool Sound, AutoEnd, Vibrate;
        public string Stats;
        public Action<bool> OnVibrate;
        public int AiSpeed = 1;
        public Action<bool> OnSound, OnAutoEnd;
        public Action<int> OnAiSpeed;
        public Action<string> OnLanguage;
        public bool InGame;
        public bool Music = true, Glow = true;
        public Action<bool> OnMusic, OnGlow;
        public bool FullOwned;
        public Action OnFullVersion, OnAchievements;
#if MIRCURIUS_REVIEW_GUEST
        public Func<string, bool> OnGuestSignIn;
#endif
    }

    /// <summary>Окно «Полная версия»: цена из магазина, покупка, восстановление.</summary>
    public sealed class UpsellModel
    {
        public bool Owned, Busy, Ready;
        public string Price;
        public Action OnBuy, OnRestore;
    }

    /// <summary>Окно «Достижения»: локальный список и кнопки Play Games.</summary>
    public sealed class AchievementsModel
    {
        public Func<string, bool> IsUnlocked;
        public int ScenariosDone, ScenariosTotal;
        public long BestSolo, BestWorth;
        public bool GamesAvailable, SignedIn;
        public Action OnSignIn, OnShowAchievements, OnShowLeaderboards;
    }

    /// <summary>Действия окна «Флот и финансы».</summary>
    public sealed class FleetActions
    {
        public Action<Upgrade> Upgrade;
        public Action<Ship> Sell;
        public Action<ShipClass> Buy;
        public Action Borrow, Repay;
        public Action<bool> Insure;
    }

    /// <summary>Весь интерфейс игры на UI Toolkit, собранный из кода. Все тексты — через Loc.</summary>
    public sealed partial class GameUI : MonoBehaviour
    {
        public event Action OnRoll, OnEndTurn, OnReroll, OnConfirmMove, OnMenu, OnShowResults, OnRematch, OnNewGame, OnFleet;
        /// <summary>Игрок выбрал то, что есть только в полной версии: показать окно покупки.</summary>
        public event Action OnUpsell;
        /// <summary>Куплена ли полная версия (задаёт контроллер).</summary>
        public Func<bool> FullOwned = () => true;
        public event Action<Contract> OnTake, OnPreviewContract;
        public event Action<string> OnLanguageChanged;

        /// <summary>Сенсорный экран: другие подсказки и крупный интерфейс.</summary>
        public bool Touch { get; private set; }
        /// <summary>Подсказки-«наставник» в первой партии.</summary>
        public bool Coach;
        /// <summary>Порты, которые важно видеть подписанными (назначения грузов и контрактов).</summary>
        public readonly HashSet<int> HotPorts = new HashSet<int>();

        UIDocument _doc;
        PanelSettings _panel;
        VisualElement _root, _overlay, _hud, _modals, _companies, _turnPanel, _turnFooter, _chips, _logPanel, _topbar;
        ScrollView _turnBody;
        Label _date, _toast, _tooltip;
        bool _companiesExpanded;
        VisualElement _portCardBack;
        ScrollView _log;
        readonly Dictionary<int, Label> _portLabels = new Dictionary<int, Label>();
        readonly Dictionary<Contract, VisualElement> _cards = new Dictionary<Contract, VisualElement>();
        Contract _preview;
        Label _dice;

        /// <summary>Анимация броска: грань кубика во время «качения».</summary>
        public void SetDiceFace(int face, bool rolling)
        {
            if (_dice == null) return;
            _dice.text = face.ToString(Loc.Culture);
            _dice.EnableInClassList("dice-rolling", rolling);
        }

        /// <summary>Всплывающая надпись над точкой карты («+655 тыс $»): поднимается и гаснет.</summary>
        public void FloatText(Vector2 world, Camera cam, string text, Color color, float seconds = 1.8f)
        {
            if (_root?.panel == null) return;
            var lab = L(text, "float-text");
            lab.pickingMode = PickingMode.Ignore;
            lab.style.color = color;
            _overlay.Add(lab);
            long t0 = -1;
            lab.schedule.Execute(ts =>
            {
                // Время берём у планировщика UI: Time.unscaledTime в момент вызова может быть устаревшим.
                if (t0 < 0) t0 = ts.now;
                float k = (ts.now - t0) / (seconds * 1000f);
                var p = RuntimePanelUtils.CameraTransformWorldToPanel(_root.panel, MapView.NearCam(world), cam);
                lab.style.left = p.x;
                lab.style.top = p.y - 30 - 50 * k;
                lab.style.opacity = Mathf.Clamp01(1.6f - 1.6f * k);
                if (k >= 1f) lab.RemoveFromHierarchy();
            }).Every(16).Until(() => lab.parent == null);
        }
        Game _game;
        float _toastUntil, _tipUntil;

        public void Init(bool touch)
        {
            Touch = touch;
            _doc = gameObject.AddComponent<UIDocument>();
            _panel = ScriptableObject.CreateInstance<PanelSettings>();
            _panel.themeStyleSheet = Resources.Load<ThemeStyleSheet>("UI/MircuriusTheme");
            _panel.scaleMode = PanelScaleMode.ScaleWithScreenSize;
            // На телефоне интерфейс крупнее: опорная высота 480 (≈0,85 dp на единицу при 420 dpi), чтобы
            // кнопки были не меньше 48 dp, а текст — не мельче 12 sp.
            _panel.referenceResolution = touch ? new Vector2Int(1280, 480) : new Vector2Int(1920, 1080);
            _panel.screenMatchMode = PanelScreenMatchMode.MatchWidthOrHeight;
            _panel.match = touch ? 1f : 0.5f;
            _panel.sortingOrder = 10;
            _doc.panelSettings = _panel;

            _root = _doc.rootVisualElement;
            var uss = Resources.Load<StyleSheet>("UI/Mircurius");
            if (uss != null) _root.styleSheets.Add(uss); else Debug.LogError("[Mircurius] UI/Mircurius.uss not found");
            _root.AddToClassList("root");
            if (touch) _root.AddToClassList("mobile");
            _root.pickingMode = PickingMode.Ignore;
            UiFonts.Apply(_root);

            _overlay = Layer("overlay");
            _hud = Layer("hud");
            _modals = Layer("modals");

            _tooltip = new Label { name = "tooltip" };
            _tooltip.AddToClassList("tooltip");
            _tooltip.pickingMode = PickingMode.Ignore;
            _tooltip.style.display = DisplayStyle.None;
            _overlay.Add(_tooltip);

            _toast = new Label();
            _toast.AddToClassList("toast");
            _toast.AddToClassList("hidden");
            _toast.pickingMode = PickingMode.Ignore;
            _root.Add(_toast);
            ApplyDirection();
            // Любое нажатие кнопки — короткий щелчок.
            _root.RegisterCallback<ClickEvent>(e => { if (e.target is Button) Sfx.Play(SfxKind.Click, 0.6f); }, TrickleDown.TrickleDown);
        }

        /// <summary>Направление письма: арабский — справа налево.</summary>
        void ApplyDirection()
        {
            _root.EnableInClassList("rtl", Loc.Rtl);
            _root.EnableInClassList("cjk", Loc.Current == "ja" || Loc.Current == "ko" || Loc.Current.StartsWith("zh"));
            UiFonts.SetDirection(_root, Loc.Rtl);
        }

        VisualElement Layer(string name)
        {
            var v = new VisualElement { name = name };
            v.style.position = Position.Absolute;
            v.style.left = 0; v.style.right = 0; v.style.top = 0; v.style.bottom = 0;
            v.pickingMode = PickingMode.Ignore;
            _root.Add(v);
            return v;
        }

        // ───────────────────────── общие утилиты ─────────────────────────

        static string T(string key) => Loc.T(key);
        /// <summary>Стрелка «куда» с учётом направления письма.</summary>
        static string Arrow => Loc.Rtl ? "← " : "→ ";   // неразрывный пробел: стрелка не отрывается от порта
        static string F(string key, params object[] a) => Loc.F(key, a);

        static Label L(string text, params string[] cls)
        {
            var l = new Label(text);
            foreach (var c in cls) l.AddToClassList(c);
            return l;
        }

        static Button B(string text, Action click, params string[] cls)
        {
            var b = new Button(click) { text = text };
            b.AddToClassList("btn");
            foreach (var c in cls) b.AddToClassList(c);
            return b;
        }

        static VisualElement Panel(params string[] cls)
        {
            var v = new VisualElement();
            v.AddToClassList("panel");
            foreach (var c in cls) v.AddToClassList(c);
            return v;
        }

        static VisualElement Row(params string[] cls)
        {
            var v = new VisualElement();
            v.AddToClassList("row");
            foreach (var c in cls) v.AddToClassList(c);
            return v;
        }

        static VisualElement Spacer()
        {
            var v = new VisualElement();
            v.AddToClassList("spacer");
            return v;
        }

        /// <summary>Кружок цвета компании с её номером — для тех, кто плохо различает цвета.</summary>
        static VisualElement Swatch(int company)
        {
            var sw = new Label(((company % 6) + 1).ToString());
            sw.AddToClassList("swatch");
            sw.style.backgroundColor = Palette.Company(company);
            return sw;
        }

        public bool IsPointerOverUI(Vector2 screenPos)
        {
            if (_root?.panel == null) return false;
            var p = RuntimePanelUtils.ScreenToPanel(_root.panel, new Vector2(screenPos.x, Screen.height - screenPos.y));
            var picked = _root.panel.Pick(p);
            return picked != null;
        }

        public bool ModalOpen => _modals.childCount > 0;

        public void Toast(string text, float seconds = 2.2f)
        {
            _toast.text = text;
            _toast.RemoveFromClassList("hidden");
            _toastUntil = Time.unscaledTime + seconds;
        }

        Rect _lastSafe;

        void Update()
        {
            if (_toast != null && Time.unscaledTime > _toastUntil) _toast.AddToClassList("hidden");
            ApplySafeArea();
            UpdateMenuBanner();
        }

        /// <summary>На телефонах с вырезом/скруглениями держим интерфейс внутри безопасной зоны.</summary>
        void ApplySafeArea()
        {
            if (_root?.panel == null) return;
            var safe = Screen.safeArea;
            if (safe == _lastSafe) return;
            _lastSafe = safe;
            var tl = RuntimePanelUtils.ScreenToPanel(_root.panel, new Vector2(safe.xMin, Screen.height - safe.yMax));
            var br = RuntimePanelUtils.ScreenToPanel(_root.panel, new Vector2(safe.xMax, Screen.height - safe.yMin));
            var full = RuntimePanelUtils.ScreenToPanel(_root.panel, new Vector2(Screen.width, Screen.height));
            foreach (var layer in new[] { _hud, _modals })
            {
                layer.style.left = Mathf.Max(0, tl.x);
                layer.style.top = Mathf.Max(0, tl.y);
                layer.style.right = Mathf.Max(0, full.x - br.x);
                layer.style.bottom = Mathf.Max(0, full.y - br.y);
            }
        }

        /// <summary>
        /// Центр области карты, не закрытой панелями (0..1 от левого нижнего угла экрана):
        /// туда камера ставит судно, чтобы оно не пряталось под панелью хода.
        /// </summary>
        public Vector2 FreeAreaAnchor() => FreeMapViewport().center;

        public Rect FreeMapViewport()
        {
            if (_root?.panel == null || _game == null) return new Rect(0f, 0f, 1f, 1f);
            float w = _root.layout.width, h = _root.layout.height;
            if (float.IsNaN(w) || w <= 0 || h <= 0) return new Rect(0f, 0f, 1f, 1f);
            float left = 0, right = w, top = 0;
            foreach (var p in new[] { _companies, _turnPanel })
            {
                if (p == null || p.resolvedStyle.display == DisplayStyle.None) continue;
                var r = p.worldBound;
                if (float.IsNaN(r.width) || r.width <= 0) continue;
                if (Touch && p == _companies && !_companiesExpanded) { top = Mathf.Max(top, r.yMax); continue; }
                if (r.center.x < w * 0.5f) left = Mathf.Max(left, r.xMax); else right = Mathf.Min(right, r.xMin);
            }
            if (_topbar != null && !float.IsNaN(_topbar.worldBound.yMax)) top = Mathf.Max(top, _topbar.worldBound.yMax);
            if (right - left < w * 0.2f) { left = 0; right = w; }
            return Rect.MinMaxRect(left / w, 0f, right / w, Mathf.Clamp01(1f - top / h));
        }

        // ───────────────────────── модальные окна ─────────────────────────

        /// <summary>Модальное окно. onBack — что делает кнопка «Назад» (null — окно нельзя закрыть «Назад»).</summary>
        VisualElement AddModal(VisualElement box, Action onBack)
        {
            var back = new VisualElement();
            back.AddToClassList("modal-back");
            back.userData = onBack;
            back.Add(box);
            _modals.Add(back);
            return back;
        }

        /// <summary>Кнопка «Назад» (Android) / Escape: закрыть верхнее окно. false — окон нет.</summary>
        public bool HandleBack()
        {
            if (_modals.childCount == 0) return false;
            var top = _modals[_modals.childCount - 1];
            (top.userData as Action)?.Invoke();
            return true;
        }

        public void CloseAllModals() => _modals.Clear();

        /// <summary>Окно сообщения. card — выйти картой из колоды (события и новости).</summary>
        public void ShowMessage(string title, string text, bool bad, string button, Action onClose, Texture2D art = null, bool card = false)
        {
            var box = Panel("modal");
            var img = Art.Image(art);
            if (img != null) box.Add(img);
            box.Add(L(title, "event-title", bad ? "danger" : "accent"));
            var body = L(text, "event-text");
            body.enableRichText = true;
            box.Add(body);
            VisualElement back = null;
            void Close() { back.RemoveFromHierarchy(); onClose?.Invoke(); }
            box.Add(B(button, Close, "btn-primary"));
            back = AddModal(box, Close);
            if (card) DealAsCard(box, bad);
        }

        /// <summary>Событие с выбором: два варианта, закрыть «Назад» нельзя.</summary>
        public void ShowChoice(string title, string text, bool bad, string opt0, string opt1, Action<int> onPick, Texture2D art = null, bool card = false)
        {
            var box = Panel("modal");
            var img = Art.Image(art);
            if (img != null) box.Add(img);
            box.Add(L(title, "event-title", bad ? "danger" : "accent"));
            box.Add(L(text, "event-text"));
            VisualElement back = null;
            box.Add(B(opt0, () => { back.RemoveFromHierarchy(); onPick(0); }, "btn-primary"));
            box.Add(B(opt1, () => { back.RemoveFromHierarchy(); onPick(1); }));
            back = AddModal(box, null);
            if (card) DealAsCard(box, bad);
        }

        public void ClosePortCard()
        {
            if (_portCardBack?.parent != null) (_portCardBack.userData as Action)?.Invoke();
            _portCardBack = null;
        }

        public void ShowPortCard(int port, string route, string fee, bool closed, Action onClose)
        {
            var box = Panel("turn", "port-sheet");
            box.name = "port-sheet";
            var content = new ScrollView(ScrollViewMode.Vertical);
            content.style.flexGrow = 1;
            box.Add(content);
            var image = Art.Image(Art.Port(port));
            if (image != null) content.Add(image);
            content.Add(L(T("tip.port"), "muted"));
            content.Add(L(Game.PortName(port), "event-title", "accent"));
            if (route != null) content.Add(L(route, "event-text"));
            if (fee != null) content.Add(L(fee, "label"));
            if (closed) content.Add(L(T("tip.closed"), "danger"));
            VisualElement back = null;
            void Close() { _portCardBack = null; back.RemoveFromHierarchy(); onClose(); }
            box.Add(B(T("btn.close"), Close, "btn-primary"));
            back = AddModal(box, Close);
            _portCardBack = back;
            back.AddToClassList("port-sheet-back");
            Animate(box, 0.35f, t =>
            {
                box.style.opacity = Mathf.Clamp01(t * 1.8f);
                box.style.translate = new Translate(0, 12f * (1f - t) * (1f - t));
            });
        }

        public void ShowConfirm(string title, string text, string yes, string no, Action onYes)
        {
            var box = Panel("modal");
            box.Add(L(title, "event-title", "accent"));
            if (!string.IsNullOrEmpty(text)) box.Add(L(text, "event-text"));
            VisualElement back = null;
            void Close() => back.RemoveFromHierarchy();
            var row = Row("btn-row");
            row.Add(B(no, Close, "grow"));
            row.Add(B(yes, () => { Close(); onYes(); }, "btn-primary", "grow", "gap-left"));
            box.Add(row);
            back = AddModal(box, Close);
        }

        public void ShowMenu(MenuModel m)
        {
            var box = Panel("modal", "menu");
            var scroll = new ScrollView(ScrollViewMode.Vertical);
            scroll.AddToClassList("menu-scroll");
            box.Add(scroll);
            VisualElement back = null;
            int page = 0;   // 0 — главное меню, 1 — «Настройки», 2 — «Об игре»
            void Close() { back.RemoveFromHierarchy(); m.OnResume?.Invoke(); }
            void Leave(Action next) { back.RemoveFromHierarchy(); next?.Invoke(); }
            void Show(int p)
            {
                page = p;
                scroll.Clear();
                if (p == 1) SettingsPage(); else if (p == 2) AboutPage(); else MainPage();
                scroll.scrollOffset = Vector2.zero;
            }

            // Главное: только действия; настройки и сведения об игре — на отдельных страницах.
            void MainPage()
            {
                scroll.Add(L(T("menu.title"), "event-title", "accent"));
                if (m.InGame) scroll.Add(B(T("menu.resume"), Close, "btn-primary"));
                scroll.Add(B(T("menu.rules"), () => Leave(m.OnRules)));
                if (m.InGame) scroll.Add(B(T("menu.newGame"), () => Leave(m.OnNewGame)));
                if (m.OnAchievements != null) scroll.Add(B(T("menu.achievements"), () => Leave(m.OnAchievements)));
                scroll.Add(B(T("menu.settings"), () => Show(1)));
                scroll.Add(B(T("menu.about"), () => Show(2)));
                if (m.OnFullVersion != null)
                    scroll.Add(B(T(m.FullOwned ? "menu.fullOwned" : "menu.fullVersion"), () => Leave(m.OnFullVersion)));
#if MIRCURIUS_REVIEW_GUEST
                if (!m.InGame && !m.FullOwned && m.OnGuestSignIn != null)
                    scroll.Add(B("Google Play guest sign-in", () => Leave(() => ShowGuestSignIn(m.OnGuestSignIn)), "btn-link"));
#endif
                if (m.OnQuit != null) scroll.Add(B(T("menu.quit"), () => Leave(m.OnQuit), "gap-top"));
                if (!m.InGame) scroll.Add(B(T("btn.close"), Close, "gap-top"));
            }

            void SettingsPage()
            {
                scroll.Add(L(T("menu.settings"), "event-title", "accent"));
                var langNames = Loc.Languages.Select(l => l.NativeName).ToList();
                int langIndex = Array.FindIndex(Loc.Languages, l => l.Code == Loc.Current);
                var lang = new DropdownField(T("menu.language"), langNames, Mathf.Max(0, langIndex));
                lang.RegisterValueChangedCallback(e =>
                {
                    int i = langNames.IndexOf(e.newValue);
                    if (i >= 0) Leave(() => m.OnLanguage?.Invoke(Loc.Languages[i].Code));
                });
                scroll.Add(lang);
                var sound = new Toggle(T("menu.sound")) { value = m.Sound };
                sound.RegisterValueChangedCallback(e => { m.Sound = e.newValue; m.OnSound?.Invoke(e.newValue); });
                scroll.Add(sound);
                var music = new Toggle(T("menu.music")) { value = m.Music };
                music.RegisterValueChangedCallback(e => { m.Music = e.newValue; m.OnMusic?.Invoke(e.newValue); });
                scroll.Add(music);
                var glow = new Toggle(T("menu.glow")) { value = m.Glow };
                glow.RegisterValueChangedCallback(e => { m.Glow = e.newValue; m.OnGlow?.Invoke(e.newValue); });
                scroll.Add(glow);
                var auto = new Toggle(T("menu.autoEnd")) { value = m.AutoEnd };
                auto.RegisterValueChangedCallback(e => { m.AutoEnd = e.newValue; m.OnAutoEnd?.Invoke(e.newValue); });
                scroll.Add(auto);
                if (Touch)
                {
                    var vib = new Toggle(T("menu.vibrate")) { value = m.Vibrate };
                    vib.RegisterValueChangedCallback(e => { m.Vibrate = e.newValue; m.OnVibrate?.Invoke(e.newValue); });
                    scroll.Add(vib);
                }
                var speeds = new List<string> { "×1", "×2", "×4" };
                var speed = new DropdownField(T("menu.aiSpeed"), speeds, m.AiSpeed >= 4 ? 2 : m.AiSpeed >= 2 ? 1 : 0);
                speed.RegisterValueChangedCallback(e =>
                {
                    m.AiSpeed = speed.index == 2 ? 4 : speed.index == 1 ? 2 : 1;
                    m.OnAiSpeed?.Invoke(m.AiSpeed);
                });
                scroll.Add(speed);
                scroll.Add(B(T("btn.back"), () => Show(0), "gap-top"));
            }

            void AboutPage()
            {
                scroll.Add(L(T("menu.about"), "event-title", "accent"));
                scroll.Add(L(F("menu.version", Application.version), "muted"));
                if (m.Stats != null)
                {
                    scroll.Add(L(T("menu.stats"), "h2"));
                    scroll.Add(L(m.Stats, "muted"));
                }
                scroll.Add(B(T("menu.privacy"), () => Application.OpenURL(PrivacyPolicyUrl), "gap-top"));
                AddAdPrivacyOptions(scroll);
                scroll.Add(B(T("btn.back"), () => Show(0), "gap-top"));
            }

            Show(0);
            // «Назад» на подстранице возвращает в главное меню, а не закрывает его.
            back = AddModal(box, () => { if (page != 0) Show(0); else Close(); });
        }

#if MIRCURIUS_REVIEW_GUEST
        void ShowGuestSignIn(Func<string, bool> signIn)
        {
            var box = Panel("modal");
            box.Add(L("Google Play guest sign-in", "event-title"));
            var password = new TextField("Guest password") { isPasswordField = true, maxLength = 128 };
            box.Add(password);
            var feedback = L("", "danger");
            box.Add(feedback);
            VisualElement back = null;
            void Close()
            {
                password.SetValueWithoutNotify("");
                if (back.parent != null) back.RemoveFromHierarchy();
            }
            void Submit()
            {
                var entered = password.value;
                password.SetValueWithoutNotify("");
                if (signIn(entered)) Close();
                else feedback.text = "Incorrect guest password.";
            }
            box.Add(B("Sign in", Submit, "btn-primary", "gap-top"));
            box.Add(B(T("btn.close"), Close));
            back = AddModal(box, Close);
        }
#endif

        /// <summary>«Как играть»: несколько карточек с правилами.</summary>
        public void ShowTutorial(Action onDone)
        {
            const int pages = 5;
            int page = 0;
            var box = Panel("modal", "tutorial");
            var counter = L("", "muted");
            var title = L("", "event-title", "accent");
            var text = L("", "event-text");
            var row = Row("btn-row");
            VisualElement back = null;
            void Close() { back.RemoveFromHierarchy(); onDone?.Invoke(); }
            Button prev = null, next = null;
            void Show()
            {
                counter.text = F("tut.page", page + 1, pages);
                title.text = T($"tut.{page + 1}.title");
                text.text = T($"tut.{page + 1}.text");
                prev.SetEnabled(page > 0);
                next.text = T(page == pages - 1 ? "tut.play" : "tut.next");
            }
            prev = B(T("tut.prev"), () => { if (page > 0) { page--; Show(); } }, "grow");
            next = B("", () => { if (page < pages - 1) { page++; Show(); } else Close(); }, "btn-primary", "grow", "gap-left");
            box.Add(counter); box.Add(title); box.Add(text);
            row.Add(prev); row.Add(next);
            box.Add(row);
            box.Add(B(T("tut.skip"), Close, "btn-link"));
            back = AddModal(box, Close);
            Show();
        }

        // ───────────────────────── экран настройки ─────────────────────────

        /// <summary>Черновик настроек: переживает смену языка и сохраняется между запусками.</summary>
        sealed class SetupDraft
        {
            public readonly List<(string name, bool ai, int cls)> Rows = new List<(string, bool, int)>();
            public int Mode, Rounds = 26;
            public bool Events = true, Deadlines = true, Broker = true, Fees = true, Spec, PassPorts, Finance = true;
            public int AiLevel = 1, Scenario;
            // v1.3: модули «Живого моря» — отдельный ключ, чтобы старые сохранённые настройки читались как прежде.
            public bool Terminals = true, Tactics = true, Hazards = true;

            const string Key = "mircurius.setup3", LivingKey = "mircurius.setup.living";
            const int Header = 11;

            public static SetupDraft Load()
            {
                var d = new SetupDraft();
                var s = PlayerPrefs.GetString(Key, "");
                var parts = s.Split('|');
                if (parts.Length >= Header + 1)
                {
                    try
                    {
                        d.Mode = Mathf.Clamp(int.Parse(parts[0]), 0, 2); d.Rounds = Mathf.Clamp(int.Parse(parts[1]), 16, 52);
                        d.Events = parts[2] == "1"; d.Deadlines = parts[3] == "1"; d.Broker = parts[4] == "1"; d.Fees = parts[5] == "1"; d.Spec = parts[6] == "1";
                        d.PassPorts = parts[7] == "1"; d.AiLevel = Mathf.Clamp(int.Parse(parts[8]), 0, 2);
                        d.Scenario = Mathf.Clamp(int.Parse(parts[9]), 0, Enum.GetValues(typeof(Scenario)).Length - 1); d.Finance = parts[10] == "1";
                        for (int i = Header; i < parts.Length && d.Rows.Count < 6; i++)
                        {
                            var r = parts[i].Split(';');
                            if (r.Length == 3) d.Rows.Add((r[0].Length == 0 ? null : r[0], r[1] == "1", int.Parse(r[2])));
                        }
                    }
                    catch (FormatException) { d = new SetupDraft(); }
                }
                if (d.Rows.Count < 2) { d.Rows.Clear(); d.Rows.Add((null, false, 1)); d.Rows.Add((null, true, 2)); d.Rows.Add((null, true, 3)); }
                var living = PlayerPrefs.GetString(LivingKey, "111");
                if (living.Length >= 3) { d.Terminals = living[0] == '1'; d.Tactics = living[1] == '1'; d.Hazards = living[2] == '1'; }
                return d;
            }

            public void Save()
            {
                static string Clean(string n) => n == null ? "" : n.Replace("|", " ").Replace(";", " ");
                var s = $"{Mode}|{Rounds}|{(Events ? 1 : 0)}|{(Deadlines ? 1 : 0)}|{(Broker ? 1 : 0)}|{(Fees ? 1 : 0)}|{(Spec ? 1 : 0)}|{(PassPorts ? 1 : 0)}|{AiLevel}|{Scenario}|{(Finance ? 1 : 0)}";
                foreach (var r in Rows) s += $"|{Clean(r.name)};{(r.ai ? 1 : 0)};{r.cls}";
                PlayerPrefs.SetString(Key, s);
                PlayerPrefs.SetString(LivingKey, $"{(Terminals ? 1 : 0)}{(Tactics ? 1 : 0)}{(Hazards ? 1 : 0)}");
                PlayerPrefs.Save();
            }
        }

        SetupDraft _draft;

        /// <summary>
        /// Готовые наборы правил. Модули по порядку: события, сроки, брокер, сборы, специализация,
        /// проход портов, финансы, терминалы, карты, опасности. Проход портов везде выключен: остановка в порту — основное правило.
        /// </summary>
        static readonly (string Key, int Rounds, bool[] Modules)[] RulePresets =
        {
            ("quick",   16, new[] { true, false, false, false, false, false, false, false, true, true }),
            ("classic", 26, new[] { true, true,  true,  true,  false, false, true,  true,  true, true }),
            ("full",    40, new[] { true, true,  true,  true,  true,  false, true,  true,  true, true }),
        };

        public void ShowSetup(Action<GameSettings> onStart, Action onContinue, Action onRules, Action onMenu,
                              Action<string> onDaily = null, string dailyInfo = null)
        {
            _hud.Clear();
            _modals.Clear();
            foreach (var l in _portLabels.Values) l.RemoveFromHierarchy();
            _portLabels.Clear();
            HotPorts.Clear();
            ResetVisuals();
            _game = null;
            ApplyDirection();
            _draft ??= SetupDraft.Load();
            var draft = _draft;

            var box = Panel("setup");
            var scroll = new ScrollView(ScrollViewMode.Vertical);
            scroll.AddToClassList("setup-scroll");
            box.Add(scroll);
            var setupBack = AddModal(box, onMenu);
            _bannerSetup = setupBack;
#if UNITY_ANDROID && !UNITY_EDITOR && !MIRCURIUS_CLOSED_ALPHA
            _bannerPlaced = false;
#endif
            var bg = Art.MenuBackground();
            if (bg != null)
            {
                setupBack.style.backgroundImage = new StyleBackground(bg);
                setupBack.AddToClassList("setup-bg");
            }

            // Сверху: «Как играть» и язык.
            var topRow = Row("lang-row");
            topRow.Add(B(T("menu.rules"), () => onRules?.Invoke(), "btn-small"));
            topRow.Add(B(T("hud.menu"), () => onMenu?.Invoke(), "btn-small", "gap-left"));
            topRow.Add(Spacer());
            var langNames = Loc.Languages.Select(l => l.NativeName).ToList();
            int langIndex = Array.FindIndex(Loc.Languages, l => l.Code == Loc.Current);
            var lang = new DropdownField(langNames, Mathf.Max(0, langIndex));
            lang.AddToClassList("lang-picker");
            topRow.Add(lang);
            scroll.Add(topRow);

            scroll.Add(L("MIRCURIUS", "setup-title"));
            scroll.Add(L(T("setup.subtitle"), "setup-sub"));

            if (onContinue != null)
            {
                scroll.Add(B(T("setup.continue"), () => { _modals.Clear(); onContinue(); }, "btn-primary"));
                scroll.Add(L(T("setup.continueHint"), "hint", "center"));
            }

            // «Партия дня»: одна и та же для всех игроков, «Соло» со сценарием дня.
            TextField firstName = null;
            bool full = FullOwned();
            string Lock(string label) => full ? label : label + T("lock.suffix");
            if (onDaily != null)
            {
                scroll.Add(B(Lock(T("setup.daily")), () =>
                {
                    if (!FullOwned()) { OnUpsell?.Invoke(); return; }
                    string n = firstName?.value?.Trim();
                    _modals.Clear();
                    onDaily(string.IsNullOrEmpty(n) ? T("setup.defaultName") : n);
                }, onContinue == null ? "btn-primary" : "btn"));
                if (!string.IsNullOrEmpty(dailyInfo)) scroll.Add(L(dailyInfo, "hint", "center"));
            }

            // Кампания, обучение и ранг капитана.
            if (CampaignData != null)
            {
                string PlayerName() { string n = firstName?.value?.Trim(); return string.IsNullOrEmpty(n) ? T("setup.defaultName") : n; }
                var camp = Row("btn-row");
                camp.Add(B(F("setup.campaign", CampaignStarsTotal(), Campaign.MaxStars), () => ShowCampaign(PlayerName()), "grow"));
                camp.Add(B(T("setup.guide"), () => { _modals.Clear(); CampaignData.OnGuide?.Invoke(PlayerName()); }, "grow", "gap-left"));
                scroll.Add(camp);
                scroll.Add(RankBlock(CampaignData.Xp));
            }

            var playersHead = L(T("setup.companies"), "h2");
            var playersBox = new VisualElement();
            scroll.Add(playersHead);
            scroll.Add(playersBox);

            var classes = ((ShipClass[])Enum.GetValues(typeof(ShipClass))).Select(CargoInfo.ClassName).ToList();
            var rows = new List<(TextField name, DropdownField who, DropdownField cls, int index)>();
            bool spec = draft.Spec;

            void AddRow(string name, bool ai, int cls)
            {
                if (rows.Count >= 6) return;
                int i = rows.Count;
                var row = new VisualElement();
                row.AddToClassList("player-row");
                row.Add(Swatch(i));
                var nameField = new TextField { value = name ?? T("co." + i), maxLength = 24 };
                nameField.AddToClassList("grow");
                var who = new DropdownField(new List<string> { T("setup.human"), T("setup.ai") }, ai ? 1 : 0);
                var clsField = new DropdownField(classes, Mathf.Clamp(cls, 0, classes.Count - 1));
                clsField.style.display = spec ? DisplayStyle.Flex : DisplayStyle.None;
                row.Add(nameField); row.Add(who); row.Add(clsField);
                playersBox.Add(row);
                rows.Add((nameField, who, clsField, i));
                if (i == 0) firstName = nameField;
            }
            foreach (var r in draft.Rows) AddRow(r.name, r.ai, r.cls);

            var rowBtns = Row();
            rowBtns.Add(B(T("setup.add"), () => AddRow(null, true, 1 + rows.Count % 4), "btn-small"));
            rowBtns.Add(B(T("setup.remove"), () =>
            {
                if (rows.Count <= 2) return;
                playersBox.RemoveAt(playersBox.childCount - 1);
                rows.RemoveAt(rows.Count - 1);
            }, "btn-small", "gap-left"));
            scroll.Add(rowBtns);

            scroll.Add(L(T("setup.match"), "h2"));
            // Без полной версии сохранённый выбор платного режима сбрасываем на бесплатный.
            if (!full) { if (draft.Mode == 2) draft.Mode = 0; draft.Scenario = 0; if (draft.AiLevel > 1) draft.AiLevel = 1; }
            var mode = new DropdownField(T("setup.victory"), new List<string> { T("setup.modeCapital"), T("setup.modeRecord"), Lock(T("setup.modeSolo")) }, Mathf.Clamp(draft.Mode, 0, 2));
            // Платный вариант без покупки: вернуть прежний выбор и показать окно «Полная версия».
            void Gate(DropdownField f, Func<int, bool> paid, int fallback)
            {
                f.RegisterValueChangedCallback(e =>
                {
                    if (FullOwned() || !paid(f.index)) return;
                    f.SetValueWithoutNotify(f.choices[fallback]);
                    OnUpsell?.Invoke();
                });
            }
            Gate(mode, i => i == 2, 0);
            scroll.Add(mode);
            string ModeHint(int i) => i == 2 ? F("setup.modeSoloHint", Money.Fmt(Rules.SoloTarget))
                                    : T(i == 1 ? "setup.modeRecordHint" : "setup.modeCapitalHint");
            var modeHint = L(ModeHint(mode.index), "hint");
            // «Соло»: одна компания (первая строка, всегда человек), соперников нет.
            void ApplySolo()
            {
                bool solo = mode.index == 2;
                for (int i = 0; i < playersBox.childCount; i++)
                    playersBox[i].style.display = solo && i > 0 ? DisplayStyle.None : DisplayStyle.Flex;
                rowBtns.style.display = solo ? DisplayStyle.None : DisplayStyle.Flex;
                if (solo && rows.Count > 0) rows[0].who.index = 0;
                playersHead.text = T(solo ? "setup.soloCompany" : "setup.companies");
            }
            mode.RegisterValueChangedCallback(e => { modeHint.text = ModeHint(mode.index); ApplySolo(); });
            scroll.Add(modeHint);
            var rounds = new SliderInt(T("setup.rounds"), 16, 52) { value = Mathf.Clamp(draft.Rounds, 16, 52), showInputField = true };

            var scenarioValues = (Scenario[])Enum.GetValues(typeof(Scenario));
            var scenario = new DropdownField(T("setup.scenario"), scenarioValues.Select(v => v == Scenario.None ? T("scen." + v) : Lock(T("scen." + v))).ToList(), Mathf.Clamp(draft.Scenario, 0, scenarioValues.Length - 1));
            Gate(scenario, i => i > 0, 0);
            scroll.Add(scenario);
            var scenarioHint = L(T("scen." + scenarioValues[scenario.index] + ".hint"), "hint");
            scenario.RegisterValueChangedCallback(e => scenarioHint.text = T("scen." + scenarioValues[Mathf.Max(0, scenario.index)] + ".hint"));
            scroll.Add(scenarioHint);
            ApplySolo();

            var opts = new VisualElement();
            opts.AddToClassList("opts");
            var tEvents = new Toggle(T("opt.events")) { value = draft.Events };
            var tDead = new Toggle(T("opt.deadlines")) { value = draft.Deadlines };
            var tBroker = new Toggle(T("opt.broker")) { value = draft.Broker };
            var tFees = new Toggle(T("opt.fees")) { value = draft.Fees };
            var tSpec = new Toggle(T("opt.spec")) { value = draft.Spec };
            var tPass = new Toggle(T("opt.passPorts")) { value = draft.PassPorts };
            var tFinance = new Toggle(T("opt.finance")) { value = draft.Finance };
            tSpec.RegisterValueChangedCallback(e =>
            {
                spec = e.newValue;
                foreach (var r in rows) r.cls.style.display = spec ? DisplayStyle.Flex : DisplayStyle.None;
            });
            var tTerm = new Toggle(T("opt.terminals")) { value = draft.Terminals };
            var tTact = new Toggle(T("opt.tactics")) { value = draft.Tactics };
            var tHaz = new Toggle(T("opt.hazards")) { value = draft.Hazards };
            opts.Add(tEvents); opts.Add(tDead); opts.Add(tBroker); opts.Add(tFees); opts.Add(tSpec); opts.Add(tPass); opts.Add(tFinance);
            opts.Add(tTerm); opts.Add(tTact); opts.Add(tHaz);

            // Правила: три готовых набора, отдельные модули и длина партии — в свёрнутом блоке «Свои правила».
            var mods = new[] { tEvents, tDead, tBroker, tFees, tSpec, tPass, tFinance, tTerm, tTact, tHaz };
            scroll.Add(L(T("setup.preset"), "h2"));
            var presetRow = Row("preset-row");
            var presetButtons = new List<Button>();
            var presetHint = L("", "hint");
            int MatchPreset()
            {
                for (int p = 0; p < RulePresets.Length; p++)
                {
                    bool same = rounds.value == RulePresets[p].Rounds;
                    for (int j = 0; j < mods.Length && same; j++) same = mods[j].value == RulePresets[p].Modules[j];
                    if (same) return p;
                }
                return -1;
            }
            void RefreshPreset()
            {
                int match = MatchPreset();
                for (int p = 0; p < presetButtons.Count; p++) presetButtons[p].EnableInClassList("preset-on", p == match);
                presetHint.text = T(match >= 0 ? "setup.preset." + RulePresets[match].Key + ".hint" : "setup.preset.custom.hint");
            }
            for (int p = 0; p < RulePresets.Length; p++)
            {
                var preset = RulePresets[p];
                var pb = B(T("setup.preset." + preset.Key), () =>
                {
                    rounds.value = preset.Rounds;
                    for (int j = 0; j < mods.Length; j++) mods[j].value = preset.Modules[j];
                    RefreshPreset();
                }, "grow", "preset-btn");
                if (p > 0) pb.AddToClassList("gap-left");
                presetButtons.Add(pb);
                presetRow.Add(pb);
            }
            scroll.Add(presetRow);
            scroll.Add(presetHint);

            var custom = new VisualElement();
            custom.AddToClassList("custom-rules");
            custom.Add(rounds);
            custom.Add(L(T("setup.modules"), "h2"));
            custom.Add(opts);
            bool customOpen = MatchPreset() < 0;
            Button customBtn = null;
            void ShowCustom()
            {
                custom.style.display = customOpen ? DisplayStyle.Flex : DisplayStyle.None;
                customBtn.text = T("setup.custom") + (customOpen ? "  ▴" : "  ▾");
            }
            customBtn = B("", () => { customOpen = !customOpen; ShowCustom(); }, "btn-small", "btn-link", "custom-toggle");
            scroll.Add(customBtn);
            scroll.Add(custom);
            ShowCustom();
            rounds.RegisterValueChangedCallback(_ => RefreshPreset());
            foreach (var t in mods) t.RegisterValueChangedCallback(_ => RefreshPreset());
            RefreshPreset();

            var aiLevel = new DropdownField(T("setup.aiLevel"), new List<string> { T("setup.aiEasy"), T("setup.aiNormal"), Lock(T("setup.aiStrong")) }, Mathf.Clamp(draft.AiLevel, 0, 2));
            Gate(aiLevel, i => i == 2, 1);
            scroll.Add(aiLevel);
            scroll.Add(L(T(Touch ? "setup.hint.touch" : "setup.hint.desktop"), "hint"));

            void Capture()
            {
                draft.Rows.Clear();
                foreach (var r in rows)
                {
                    string n = r.name.value?.Trim();
                    // Имя по умолчанию не запоминаем — после смены языка оно переведётся.
                    if (string.IsNullOrEmpty(n) || n == T("co." + r.index)) n = null;
                    draft.Rows.Add((n, r.who.index == 1, Mathf.Max(0, r.cls.index)));
                }
                draft.Mode = mode.index; draft.Rounds = rounds.value;
                draft.Events = tEvents.value; draft.Deadlines = tDead.value; draft.Broker = tBroker.value; draft.Fees = tFees.value; draft.Spec = tSpec.value;
                draft.PassPorts = tPass.value; draft.AiLevel = Mathf.Max(0, aiLevel.index);
                draft.Scenario = Mathf.Max(0, scenario.index); draft.Finance = tFinance.value;
                draft.Terminals = tTerm.value; draft.Tactics = tTact.value; draft.Hazards = tHaz.value;
            }

            lang.RegisterValueChangedCallback(e =>
            {
                int i = langNames.IndexOf(e.newValue);
                if (i < 0) return;
                Capture();
                OnLanguageChanged?.Invoke(Loc.Languages[i].Code);
            });

            // Кнопка старта закреплена внизу окна — не уезжает за край на телефоне.
            var start = B(T("setup.start"), () =>
            {
                Capture();
                draft.Save();
                bool solo = mode.index == 2;
                if (!FullOwned() && (solo || scenario.index > 0 || aiLevel.index == 2)) { OnUpsell?.Invoke(); return; }
                var s = new GameSettings
                {
                    FullVersion = FullOwned(),
                    Mode = solo ? VictoryMode.Solo : mode.index == 1 ? VictoryMode.Record : VictoryMode.Capital,
                    Rounds = rounds.value,
                    Events = tEvents.value, Deadlines = tDead.value, Broker = tBroker.value, Fees = tFees.value,
                    Specialization = tSpec.value, PassPorts = tPass.value, AiLevel = Mathf.Max(0, aiLevel.index),
                    Scenario = scenarioValues[Mathf.Max(0, scenario.index)], Finance = tFinance.value,
                    Terminals = tTerm.value, Tactics = tTact.value, Hazards = tHaz.value,
                    Seed = Environment.TickCount
                };
                foreach (var r in solo ? rows.Take(1) : rows)
                    s.Players.Add(new PlayerSetup
                    {
                        Name = string.IsNullOrWhiteSpace(r.name.value) ? T("setup.defaultName") : r.name.value.Trim(),
                        IsAI = !solo && r.who.index == 1,
                        StartClass = (ShipClass)Mathf.Max(0, r.cls.index)
                    });
                _modals.Clear();
                onStart(s);
            }, "btn-primary", "setup-start");
            box.Add(start);
        }

        // ───────────────────────── игровой HUD ─────────────────────────

        public void BindGame(Game g)
        {
            _game = g;
            _hud.Clear();
            _modals.Clear();
            _cards.Clear();
            _preview = null;
            ResetVisuals();
            foreach (var l in _portLabels.Values) l.RemoveFromHierarchy();
            _portLabels.Clear();
            ApplyDirection();

            _topbar = new VisualElement();
            _topbar.AddToClassList("topbar");
            var left = new VisualElement();
            left.AddToClassList("topbar-left");
            left.Add(B(T("hud.menu"), () => OnMenu?.Invoke(), "btn-small", "menu-btn"));
            left.Add(L("MIRCURIUS", "brand"));
            _date = L("", "label", "date");
            left.Add(_date);
            _topbar.Add(left);
            _chips = Row("chips");
            _topbar.Add(_chips);
            var right = Row("topbar-right");
            _hotBtn = B("", ShowHotList, "btn-small", "hot-btn");
            right.Add(_hotBtn);
            right.Add(B(T("hud.log"), () => _logPanel.ToggleInClassList("open"), "btn-small", "log-toggle"));
            _topbar.Add(right);
            _hud.Add(_topbar);

            _companiesExpanded = false;
            _companies = Panel("companies");
            _hud.Add(_companies);

            _logPanel = Panel("log");
            _logPanel.Add(L(T("hud.log"), "h2"));
            _log = new ScrollView(ScrollViewMode.Vertical);
            _logPanel.Add(_log);
            _hud.Add(_logPanel);

            _turnPanel = Panel("turn");
            _turnBody = new ScrollView(ScrollViewMode.Vertical);
            _turnBody.AddToClassList("turn-body");
            _turnPanel.Add(_turnBody);
            _turnFooter = new VisualElement();
            _turnFooter.AddToClassList("turn-footer");
            _turnPanel.Add(_turnFooter);
            _hud.Add(_turnPanel);

            BuildFeed();
            _replaying = true;
            foreach (var e in g.Log) AppendLog(e);
            _replaying = false;
            _log.schedule.Execute(() => _log.scrollOffset = new Vector2(0, float.MaxValue)).StartingIn(30);
            g.Logged -= AppendLog;
            g.Logged += AppendLog;

            for (int p = 0; p < WorldData.Ports.Length; p++)
            {
                var lab = L(Game.PortName(p), "port-label");
                lab.pickingMode = PickingMode.Ignore;
                _overlay.Add(lab);
                _portLabels[p] = lab;
            }
        }

        public void Unbind()
        {
            if (_game != null) _game.Logged -= AppendLog;
            _game = null;
        }

        void AppendLog(LogEntry e)
        {
            if (_log == null) return;
            string color = e.Kind switch
            {
                LogKind.Good => Palette.Html(Palette.Company(e.Company)),
                LogKind.Bad => Palette.Html(Palette.Danger),
                LogKind.News => Palette.Html(Palette.Accent),
                LogKind.Money => "#C9D6DD",
                _ => "#9FB3BE"
            };
            var l = new Label($"<color=#5F7785>{F("hud.roundShort", e.Round)}</color>  <color={color}>{e.Text}</color>");
            l.enableRichText = true;
            l.AddToClassList("log-line");
            if (e.Kind == LogKind.News)
            {
                // Новости можно перечитать: нажатие открывает окно с текстом.
                l.AddToClassList("log-news");
                var entry = e;
                l.RegisterCallback<ClickEvent>(_ => ShowMessage(F("hud.newsTitle", F("hud.roundShort", entry.Round)), entry.Text.ToString(), false, T("btn.ok"), null));
            }
            _log.Add(l);
            while (_log.childCount > 120) _log.RemoveAt(0);
            if (!_replaying) _log.schedule.Execute(() => _log.scrollOffset = new Vector2(0, float.MaxValue)).StartingIn(30);
            Feed(e);
        }

        public void RefreshTop()
        {
            var g = _game;
            if (g == null) return;
            _date.text = F("hud.round", g.Round, g.Settings.Rounds, g.DateLabel);
            _chips.Clear();
            // Севморпуть — только пока открыт (июль–октябрь); закрытый путь и так виден пунктиром на карте.
            if (g.NsrOpen) _chips.Add(L(T("chip.nsrOpen"), "chip", "chip-good"));
            // События рынка: одно — плашкой, несколько — одной кнопкой «Новости: N» со списком.
            var effects = g.Effects.ToList();
            static bool Good(GlobalEffect t) => t == GlobalEffect.FuelDrop || t == GlobalEffect.CargoBoom;
            if (effects.Count == 1)
                _chips.Add(L(F("chip.until", effects[0].Title, effects[0].UntilRound), "chip", Good(effects[0].Type) ? "chip-good" : "chip-bad"));
            else if (effects.Count > 1)
            {
                string list = string.Join("\n", effects.Select(e => F("chip.until", e.Title, e.UntilRound)));
                bool allGood = effects.All(e => Good(e.Type)), allBad = effects.All(e => !Good(e.Type));
                _chips.Add(B(F("chip.news", effects.Count),
                    () => ShowMessage(F("news.window", g.DateLabel), list, false, T("btn.ok"), null),
                    "chip", "chip-btn", allGood ? "chip-good" : allBad ? "chip-bad" : "chip"));
            }
            var mission = Campaign.Of(g);
            if (mission != null) _chips.Add(MissionChip(g, mission));
            else _chips.Add(L(g.Settings.Mode == VictoryMode.Solo ? F("chip.goalSolo", Money.Fmt(Rules.SoloTarget))
                       : T(g.Settings.Mode == VictoryMode.Capital ? "chip.goalCapital" : "chip.goalRecord"), "chip", "chip-goal"));
            RefreshHotButton();
        }

        public void RefreshCompanies()
        {
            var g = _game;
            if (g == null) return;
            _companies.Clear();
            if (Touch)
            {
                var toggle = B("", () => { _companiesExpanded = !_companiesExpanded; RefreshCompanies(); }, "company-switch");
                toggle.tooltip = T("setup.companies");
                toggle.Add(Swatch(g.Active.Index));
                toggle.Add(_companiesExpanded ? L(T("setup.companies"), "small") : MoneyLabel(g.Active));
                toggle.Add(L(_companiesExpanded ? "▴" : "▾", "small"));
                _companies.Add(toggle);
                if (!_companiesExpanded) return;
            }
            else
            {
                // На компьютере — коротко: имя и деньги; подробности по нажатию на заголовок или строку.
                var head = B(T("setup.companies") + (_companyDetails ? "  ▴" : "  ▾"), ToggleCompanyDetails, "btn-link", "companies-head");
                _companies.Add(head);
            }
            bool details = Touch || _companyDetails;
            foreach (var c in g.Companies)
            {
                var row = new VisualElement();
                row.AddToClassList("company-row");
                if (!Touch) row.RegisterCallback<ClickEvent>(_ => ToggleCompanyDetails());
                if (c.Index == g.CurrentCompany && !g.IsOver) row.AddToClassList("active");
                row.Add(Swatch(c.Index));
                var info = new VisualElement();
                info.AddToClassList("company-info");
                info.Add(L(c.Name + (c.IsAI ? T("hud.aiTag") : ""), "company-name"));
                if (g.Settings.Mode == VictoryMode.Record)
                    info.Add(L(F("hud.recordLine", c.RecordPoints, Money.Fmt(c.Money)), "company-money", c.Money < 0 ? "danger" : "accent"));
                else info.Add(MoneyLabel(c));
                if (g.Settings.Mode == VictoryMode.Solo)
                    info.Add(L(F("hud.soloProgress", Money.Fmt(c.NetWorth), Money.Fmt(Rules.SoloTarget)), "company-stats"));
                row.Add(info);
                _companies.Add(row);
                if (!details) continue;
                string stats = F("hud.stats", c.Delivered);
                if (c.DeliveredLate > 0) stats += F("hud.statsLate", c.DeliveredLate);
                stats += F("hud.ships", c.Ships.Count(s => !s.Sunk));
                int terms = g.Settings.Terminals ? g.TerminalCount(c) : 0;
                if (terms > 0) stats += F("hud.terminals", terms);
                if (g.Settings.Tactics && c.Hand.Count > 0) stats += F("hud.cards", c.Hand.Count);
                info.Add(L(stats, "company-stats"));
                if (c.Debt > 0 || c.Insured)
                {
                    string fin = c.Debt > 0 ? F("hud.debt", Money.Fmt(c.Debt)) : "";
                    if (c.Insured) fin += (fin.Length > 0 ? " · " : "") + T("hud.insured");
                    info.Add(L(fin, "company-stats", c.Debt > 0 ? "warn" : "good"));
                }
            }
        }

        bool _companyDetails;

        void ToggleCompanyDetails()
        {
            _companyDetails = !_companyDetails;
            RefreshCompanies();
        }

        // ───────────────────────── панель хода ─────────────────────────

        public void RenderTurn(TurnPhase phase, int roll, IList<LocText> report, MapGraph.Move selected)
        {
            var g = _game;
            if (g == null) return;
            var comp = g.Active;
            var ship = g.ActiveShip;
            var node = g.Map.Nodes[ship.Node];
            _turnBody.Clear();
            _turnFooter.Clear();
            _cards.Clear();
            _rollBtn = _endBtn = _sailBtn = _guideTakeBtn = null;
            if (Touch && phase == TurnPhase.Choose && _summary != null)
            {
                _summary.RemoveFromHierarchy();
                _summary = null;
            }
            _turnPanel.EnableInClassList("turn-over", phase == TurnPhase.Over);
            _turnPanel.EnableInClassList("sailing", phase == TurnPhase.Choose || phase == TurnPhase.Moving || phase == TurnPhase.Ai);

            if (phase == TurnPhase.Over)
            {
                RenderOverSummary();
                SetupGuide();
                return;
            }

            var head = new VisualElement();
            head.AddToClassList("ship-head");
            head.Add(Swatch(comp.Index));
            var thumb = Art.Image(Art.Ship(ship.Class), "ship-thumb");
            if (thumb != null) head.Add(thumb);
            var headText = new VisualElement();
            headText.AddToClassList("grow");
            headText.Add(L(comp.Name, "title"));
            // Шапка в две короткие строки: компания; судно, тип и где оно. Модернизации видны на самой фишке
            // и в окне «Флот и финансы».
            string shipLine = F("turn.shipLine", ship.Name, CargoInfo.ClassName(ship.Class));
            if (comp.Ships.Count > 1) shipLine += F("turn.shipIndex", g.CurrentShip + 1, comp.Ships.Count);
            shipLine += " · " + F(node.Port >= 0 ? "turn.inPort" : "turn.atSea", node.Name);
            headText.Add(L(shipLine, "muted", "ship-line"));
            head.Add(headText);
            _turnBody.Add(head);

            if (Coach && phase != TurnPhase.Ai)
            {
                string key = phase switch
                {
                    TurnPhase.PreRoll => node.Port >= 0 && ship.FreeHolds > 0 && !g.PortClosed(node.Port) ? "coach.preroll.port" : "coach.preroll.sea",
                    TurnPhase.Choose => Touch ? "coach.choose.touch" : "coach.choose.desktop",
                    TurnPhase.PostMove => node.Port >= 0 ? "coach.post.port" : "coach.post.sea",
                    _ => null
                };
                if (key != null) _turnBody.Add(L(T(key), "coach"));
            }
            // Обучение: шаг без кнопки (доплыть до порта назначения) — подсказка в панели.
            if (GuideStep != null && ship.HasCargo && phase != TurnPhase.Ai) _turnBody.Add(L(T("guide.deliver"), "coach"));

            // Итоги хода игрока — всплывающей карточкой над картой; ход ИИ — в панели, где больше ничего нет.
            if (!comp.IsAI) FeedReport(report, comp.Index);
            else if (report != null && report.Count > 0)
            {
                SkipReport(report);
                var rep = new VisualElement();
                rep.AddToClassList("report");
                foreach (var line in report)
                {
                    string s = line.ToString();
                    bool minus = s.Contains("−");
                    rep.Add(L(s, "report-line", minus ? "muted" : "good"));
                }
                _turnBody.Add(rep);
            }

            RenderHolds(ship);

            // Биржа порта — до броска и после прихода. Сразу после трюмов, чтобы на телефоне была видна.
            if (node.Port >= 0 && (phase == TurnPhase.PreRoll || phase == TurnPhase.PostMove) && !comp.IsAI)
                RenderMarket(ship, node.Port);

            // Тактические карты на руке (и действующие эффекты карт).
            if (!comp.IsAI) RenderHand(phase, ship);

            // Флот и финансы: модернизация, покупка и продажа судов, кредит, страховка.
            if (!comp.IsAI && (phase == TurnPhase.PreRoll || phase == TurnPhase.PostMove || phase == TurnPhase.Skipped))
                _turnBody.Add(B(T("fleet.open"), () => OnFleet?.Invoke(), "btn-small", "gap-top"));

            RenderFooter(phase, roll, selected);
            SetupGuide();
        }

        void RenderHolds(Ship ship)
        {
            var g = _game;
            int used = ship.Holds.Count(h => h != null);
            _turnBody.Add(L(T("turn.holds"), "h2"));
            // Трюмы — ряд слотов: картинка груза, порт назначения, оплата, шкала срока. Пустой слот — пунктир.
            var slots = Row("hold-slots");
            var warnings = new List<VisualElement>();
            for (int i = 0; i < ship.HoldCount; i++)
            {
                var h = ship.Holds[i];
                var slot = new VisualElement();
                slot.AddToClassList("hold-slot");
                if (h == null)
                {
                    slot.AddToClassList("hold-slot-empty");
                    slot.Add(L(T("turn.slotFree"), "muted", "small", "center"));
                    slots.Add(slot);
                    continue;
                }
                var est = g.EstimateDelivery(ship, h, true);
                long payNow = g.PayOnDelivery(ship, h);
                var col = Palette.Cargo(h.Cargo);
                slot.style.borderTopColor = col; slot.style.borderBottomColor = col;
                slot.style.borderLeftColor = col; slot.style.borderRightColor = col;
                var thumb = CargoThumb(h.Cargo, "slot-thumb");
                slot.Add(thumb);
                slot.Add(L(Arrow + Game.PortName(h.To), "slot-port"));
                slot.Add(L(Money.Fmt(payNow), "contract-pay", "slot-pay"));
                if (g.Settings.Deadlines)
                {
                    slot.Add(TimeBar(h.DeadlineTurns, Mathf.Min(h.TurnsElapsed, h.DeadlineTurns), est.Turns));
                    slot.Add(L(h.IsLate ? F("turn.late", h.TurnsElapsed - h.DeadlineTurns) : F("turn.left", h.TurnsLeft),
                        h.IsLate || est.TooLate ? "danger" : "muted", "slot-left"));
                }
                if (h.IsLate && g.Settings.Deadlines) warnings.Add(L(F("turn.payNow", Money.Fmt(payNow), Money.Fmt(h.Pay)), "warn"));
                if (est.TooLate) warnings.Add(L(Game.PortName(h.To) + ": " + T("warn.tooLate"), "danger", "small"));
                slot.RegisterCallback<PointerEnterEvent>(_ => { if (!Touch) OnPreviewContract?.Invoke(h); });
                slot.RegisterCallback<PointerLeaveEvent>(_ => { if (!Touch) OnPreviewContract?.Invoke(null); });
                slot.RegisterCallback<ClickEvent>(_ => { if (Touch) SetPreview(_preview == h ? null : h); });
                FlyIntoSlot(h, thumb);
                slots.Add(slot);
            }
            _turnBody.Add(slots);
            foreach (var w in warnings) _turnBody.Add(w);
            if (used == 0) _turnBody.Add(L(T("turn.holdsEmpty"), "muted", "holds-empty"));
            _flyContract = null;
        }

        void RenderMarket(Ship ship, int port)
        {
            var g = _game;
            var comp = g.Companies[ship.Owner];
            var portArt = Art.Image(Art.Port(port), "art-port");
            if (portArt != null) _turnBody.Add(portArt);
            _turnBody.Add(L(F("market.title", Game.PortName(port)), "h2"));
            if (g.PortClosed(port)) { _turnBody.Add(L(T("market.closed"), "danger")); return; }

            var other = ship.Holds.FirstOrDefault(h => h != null);
            foreach (var c in g.Market[port])
            {
                var card = new VisualElement();
                card.AddToClassList("contract");
                var ccol = Palette.Cargo(c.Cargo);
                card.style.borderLeftColor = ccol;
                var thumb = CargoThumb(c.Cargo, "card-thumb");
                if (!Touch) card.Add(thumb);
                var body = new VisualElement();
                body.AddToClassList("contract-body");
                var est = g.EstimateDelivery(ship, c);
                // Главное крупно: куда и сколько чистыми за ход. Остальное — строкой ниже и в подробностях
                // (на телефоне подробности открываются первым касанием карточки).
                var r1 = Row();
                r1.Add(Touch ? thumb : CargoTag(c.Cargo));
                r1.Add(Spacer());
                r1.Add(L(F("market.perTurn", Money.Fmt(est.Net / Math.Max(1, est.Turns))), est.Net > 0 ? "contract-pay" : "contract-loss"));
                body.Add(r1);
                if (c.Hot || c.Rush) body.Add(SpecialTag(c));
                if (c.Hot) card.AddToClassList("contract-hot");
                body.Add(L(Arrow + Game.PortName(c.To), "contract-to"));
                var r2 = Row();
                r2.Add(L(CargoInfo.Name(c.Cargo) + " · " + Money.Fmt(c.Pay), "muted", "small", "shrink"));
                if (other != null && other.To == c.To) r2.Add(L(T("market.sameWay"), "tag-good", "gap-left"));
                body.Add(r2);

                var details = new VisualElement();
                details.AddToClassList("contract-details");
                string line = F("market.eta", c.Distance, est.Turns);
                if (g.Settings.Deadlines) line += F("market.deadline", c.DeadlineTurns);
                details.Add(L(line, "muted", "small"));
                if (g.Settings.Deadlines) details.Add(TimeBar(c.DeadlineTurns, 0, est.Turns));
                details.Add(L(F("market.net", Money.Fmt(est.Net)), est.Net > 0 ? "good" : "danger", "small"));
                body.Add(details);
                if (est.TooLate) body.Add(L(T("warn.tooLate"), "danger", "small"));
                else if (est.LikelyLate) body.Add(L(T("warn.likelyLate"), "warn", "small"));

                int cost = g.TakeCost(ship, c, out string reason);
                if (cost < 0) body.Add(L(reason, "reason"));
                card.Add(body);
                if (cost >= 0)
                {
                    var take = B(cost == 0 ? T("market.take") : F("market.broker", Money.Fmt(cost)), () => TakeWithFly(c, thumb), "take-btn");
                    card.Add(take);
                    if (c == GuideContract) { _guideTakeBtn = take; card.AddToClassList("previewed"); }
                }
                else card.AddToClassList("contract-off");

                // Наведение мышью — подсветка маршрута; на телефоне первое касание карточки показывает маршрут,
                // второе — берёт контракт.
                card.RegisterCallback<PointerEnterEvent>(_ => { if (!Touch) SetPreview(c); });
                card.RegisterCallback<PointerLeaveEvent>(_ => { if (!Touch && _preview == c) SetPreview(null); });
                card.RegisterCallback<ClickEvent>(e =>
                {
                    if ((e.target as VisualElement)?.GetFirstOfType<Button>() != null) return;
                    if (Touch && _preview != c) SetPreview(c);
                    else if (cost >= 0) TakeWithFly(c, thumb);
                });
                if (_preview == c) card.AddToClassList("previewed");
                _cards[c] = card;
                _turnBody.Add(card);
            }
            if (g.Settings.Broker) _turnBody.Add(L(T("market.hint"), "hint"));
            if (Touch) _turnBody.Add(L(T("market.hint.touch"), "hint"));

            if (g.CanReroll(ship))
                _turnBody.Add(B(F("market.reroll", Money.Fmt(Rules.BrokerFee)), () => OnReroll?.Invoke(), "btn-small"));

            RenderTerminal(ship, port);
        }

        // ───────────────────────── флот и финансы ─────────────────────────

        /// <summary>Окно «Флот и финансы»: перерисовывается после каждого действия.</summary>
        public void ShowFleet(FleetActions a)
        {
            var g = _game;
            if (g == null) return;
            var box = Panel("modal", "fleet");
            var scroll = new ScrollView(ScrollViewMode.Vertical);
            scroll.AddToClassList("menu-scroll");
            box.Add(scroll);
            VisualElement back = null;
            void Close() => back.RemoveFromHierarchy();

            void Render()
            {
                scroll.Clear();
                var comp = g.Active;
                var ship = g.ActiveShip;
                int port = g.Map.Nodes[ship.Node].Port;
                bool inPort = port >= 0 && !g.PortClosed(port);
                void Act(Action act) { act(); Render(); }

                scroll.Add(L(T("fleet.title"), "event-title", "accent"));
                scroll.Add(L(F("fleet.money", Money.Fmt(comp.Money), Money.Fmt(comp.NetWorth)), "label"));

                // Суда компании.
                scroll.Add(L(T("fleet.ships"), "h2"));
                foreach (var s in comp.Ships)
                {
                    var row = new VisualElement();
                    row.AddToClassList("fleet-ship");
                    if (s == ship) row.AddToClassList("current");
                    var th = Art.Image(Art.Ship(s.Class), "ship-thumb");
                    if (th != null) row.Add(th);
                    var info = new VisualElement(); info.AddToClassList("upg-info");
                    info.Add(L(F("turn.shipLine", s.Name, CargoInfo.ClassName(s.Class)), "label"));
                    var at = g.Map.Nodes[s.Node];
                    info.Add(L(F("fleet.shipInfo", s.CargoCount, s.HoldCount, at.Name), "muted"));
                    if (s.Upgrades != Upgrade.None)
                        info.Add(L(string.Join(" · ", Game.AllUpgrades.Where(s.Has).Select(u => T("upg." + u))), "muted", "small"));
                    if (s.BoughtRound > 0 || s.UpgradeSpent > 0) info.Add(L(F("fleet.bookValue", Money.Fmt(g.BookValue(s))), "muted", "small"));
                    row.Add(info);
                    if (g.CanSellShip(s, out _))
                        row.Add(B(F("fleet.sell", Money.Fmt(g.BookValue(s))), () => Act(() => a.Sell?.Invoke(s)), "btn-small"));
                    scroll.Add(row);
                }

                // Модернизация судна, которое сейчас ходит.
                scroll.Add(L(F("fleet.upgrades", ship.Name), "h2"));
                if (!inPort) scroll.Add(L(T("err.upgradeInPort"), "hint"));
                foreach (var u in Game.AllUpgrades)
                {
                    var row = Row("upg-row");
                    var info = new VisualElement(); info.AddToClassList("upg-info");
                    info.Add(L(T("upg." + u), "label"));
                    info.Add(L(T("upg." + u + ".hint"), "muted", "small"));
                    row.Add(info);
                    if (ship.Has(u)) row.Add(L(T("fleet.owned"), "tag-good"));
                    else
                    {
                        bool ok = g.CanUpgrade(ship, u, out _);
                        var b = B(Money.Fmt(Game.UpgradePrice(u)), () => Act(() => a.Upgrade?.Invoke(u)), "btn-small", "take-btn");
                        b.SetEnabled(ok);
                        row.Add(b);
                    }
                    scroll.Add(row);
                }

                // Покупка судна.
                if (comp.Ships.Count(s => !s.Sunk) < g.MaxShips || !g.Settings.FullVersion)
                {
                    scroll.Add(L(F("market.buy", Money.Fmt(Rules.ShipPrice)), "h2"));
                    if (g.CanBuyShip(comp, out string why))
                    {
                        scroll.Add(L(T("market.buyHint"), "hint"));
                        if (g.Settings.Specialization)
                        {
                            var buyRow = new VisualElement(); buyRow.AddToClassList("opts");
                            foreach (ShipClass sc in Enum.GetValues(typeof(ShipClass)))
                            {
                                if (sc == ShipClass.Universal) continue;   // универсал получает 80% оплаты — в покупке он ловушка
                                buyRow.Add(B(CargoInfo.ClassName(sc), () => Act(() => a.Buy?.Invoke(sc)), "btn-small", "half"));
                            }
                            scroll.Add(buyRow);
                        }
                        else scroll.Add(B(F("fleet.buyShip", Money.Fmt(Rules.ShipPrice)), () => Act(() => a.Buy?.Invoke(ShipClass.Universal)), "btn-small"));
                    }
                    else
                    {
                        scroll.Add(L(F("fleet.buyNo", why), "hint"));
                        if (!g.Settings.FullVersion && comp.Ships.Count(s => !s.Sunk) >= g.MaxShips)
                            scroll.Add(B(T("menu.fullVersion"), () => { Close(); OnUpsell?.Invoke(); }, "btn-small"));
                    }
                }

                // Финансы.
                if (g.Settings.Finance)
                {
                    scroll.Add(L(T("fleet.finance"), "h2"));
                    scroll.Add(L(F("fin.debt", Money.Fmt(comp.Debt), Money.Fmt(Rules.MaxDebt), Rules.LoanInterestPct), "label"));
                    var fr = Row("btn-row");
                    var borrow = B(F("fin.borrow", Money.Fmt(Rules.LoanStep)), () => Act(() => a.Borrow?.Invoke()), "btn-small", "grow");
                    borrow.SetEnabled(g.CanBorrow(comp));
                    var repay = B(F("fin.repay", Money.Fmt(g.RepayAmount(comp))), () => Act(() => a.Repay?.Invoke()), "btn-small", "grow", "gap-left");
                    repay.SetEnabled(g.CanRepay(comp));
                    fr.Add(borrow); fr.Add(repay);
                    scroll.Add(fr);
                    scroll.Add(L(T("fin.hint"), "hint"));
                    var ins = new Toggle(F("fin.insurance", Money.Fmt(g.InsurancePremium(comp)))) { value = comp.Insured };
                    ins.RegisterValueChangedCallback(e => Act(() => a.Insure?.Invoke(e.newValue)));
                    scroll.Add(ins);
                    scroll.Add(L(T("fin.insuranceHint"), "hint"));
                }
            }

            Render();
            box.Add(B(T("btn.close"), Close, "btn-primary", "gap-top"));
            back = AddModal(box, Close);
        }

        // ───────────────────────── полная версия и достижения ─────────────────────────

        VisualElement _upsellBack;

        /// <summary>Окно «Полная версия». Повторный вызов обновляет открытое окно (цена пришла, покупка прошла).</summary>
        public void ShowUpsell(UpsellModel m)
        {
            _upsellBack?.RemoveFromHierarchy();
            var box = Panel("modal");
            var img = Art.Image(Art.MenuBackground());
            if (img != null) box.Add(img);
            box.Add(L(T(m.Owned ? "full.ownedTitle" : "full.title"), "event-title", "accent"));
            box.Add(L(T(m.Owned ? "full.ownedText" : "full.text"), "event-text"));
            if (!m.Owned)
            {
                foreach (var k in new[] { "full.f1", "full.f2", "full.f3", "full.f4", "full.f5" }) box.Add(L("•  " + T(k), "label"));
                string price = m.Ready ? F("full.buy", m.Price) : T(m.Busy ? "full.busy" : "full.loading");
                var buy = B(price, () => m.OnBuy?.Invoke(), "btn-primary", "gap-top");
                buy.SetEnabled(m.Ready && !m.Busy);
                box.Add(buy);
                var restore = B(T("full.restore"), () => m.OnRestore?.Invoke(), "btn-link");
                restore.SetEnabled(!m.Busy);
                box.Add(restore);
                box.Add(L(T("full.note"), "hint"));
            }
            VisualElement back = null;
            void Close() { back.RemoveFromHierarchy(); _upsellBack = null; }
            box.Add(B(T("btn.close"), Close, m.Owned ? "btn-primary" : "btn", "gap-top"));
            back = AddModal(box, Close);
            _upsellBack = back;
        }

        public bool UpsellOpen => _upsellBack != null && _upsellBack.parent != null;

        public void ShowAchievements(AchievementsModel m)
        {
            var box = Panel("modal", "menu");
            var scroll = new ScrollView(ScrollViewMode.Vertical);
            scroll.AddToClassList("menu-scroll");
            box.Add(scroll);
            int got = Achievements.All.Count(id => m.IsUnlocked(id));
            scroll.Add(L(T("ach.title"), "event-title", "accent"));
            scroll.Add(L(F("ach.progress", got, Achievements.All.Length), "muted"));
            if (m.BestSolo > 0) scroll.Add(L(F("ach.bestSolo", m.BestSolo), "label"));
            if (m.BestWorth > 0) scroll.Add(L(F("ach.bestWorth", Money.Fmt(m.BestWorth)), "label"));
            foreach (var id in Achievements.All)
            {
                bool on = m.IsUnlocked(id);
                var row = Row("upg-row");
                var dot = new VisualElement();
                dot.AddToClassList("ach-dot");
                if (on) dot.AddToClassList("ach-on");
                row.Add(dot);
                var info = new VisualElement(); info.AddToClassList("upg-info");
                info.Add(L(T("ach." + id + ".title"), on ? "label" : "muted"));
                string text = T("ach." + id + ".text");
                if (id == Achievements.AllScenarios && !on) text += F("ach.scenariosProgress", m.ScenariosDone, m.ScenariosTotal);
                info.Add(L(text, "muted", "small"));
                row.Add(info);
                scroll.Add(row);
            }
            if (m.GamesAvailable)
            {
                scroll.Add(L(T("ach.playGames"), "h2"));
                if (m.SignedIn)
                {
                    var r = Row("btn-row");
                    r.Add(B(T("ach.showPgs"), () => m.OnShowAchievements?.Invoke(), "btn-small", "grow"));
                    r.Add(B(T("ach.showBoards"), () => m.OnShowLeaderboards?.Invoke(), "btn-small", "grow", "gap-left"));
                    scroll.Add(r);
                }
                else scroll.Add(B(T("ach.signIn"), () => m.OnSignIn?.Invoke(), "btn-small"));
            }
            VisualElement back = null;
            void Close() => back.RemoveFromHierarchy();
            box.Add(B(T("btn.close"), Close, "btn-primary", "gap-top"));
            back = AddModal(box, Close);
        }

        void SetPreview(Contract c)
        {
            if (_preview == c) return;
            _preview = c;
            foreach (var kv in _cards) kv.Value.EnableInClassList("previewed", kv.Key == c);
            OnPreviewContract?.Invoke(c);
        }

        public Contract Previewed => _preview;
        public void ClearPreview() { _preview = null; }

        void RenderFooter(TurnPhase phase, int roll, MapGraph.Move selected)
        {
            var g = _game;
            if (phase == TurnPhase.Ai)
            {
                _turnFooter.Add(L(roll > 0 ? F("turn.aiRoll", roll) : T("turn.aiPlan"), "h2"));
                return;
            }
            var diceRow = Row("dice-row");
            _dice = L(roll > 0 ? roll.ToString(Loc.Culture) : "?", "dice");
            diceRow.Add(_dice);
            var col = new VisualElement();
            col.AddToClassList("dice-col");
            if (phase == TurnPhase.PreRoll)
            {
                var b = B(T("turn.roll"), () => OnRoll?.Invoke(), "btn-primary");
                if (Coach || GuideStep == "roll") b.AddToClassList("pulse");
                _rollBtn = b;
                col.Add(b);
                col.Add(L(T(g.Settings.PassPorts ? "turn.rollHint.pass" : "turn.rollHint"), "hint"));
            }
            else if (phase == TurnPhase.Choose)
            {
                if (selected != null)
                {
                    var target = g.Map.Nodes[selected.End];
                    _sailBtn = B(F("turn.sail", target.Name, selected.Path.Count - 1), () => OnConfirmMove?.Invoke(), "btn-primary");
                    col.Add(_sailBtn);
                    string risk = HazardWarning(g, g.ActiveShip, selected);
                    if (risk != null) col.Add(L(risk, "danger", "small"));
                }
                else col.Add(L(T("turn.choose"), "label"));
                col.Add(L(T(Touch ? "turn.chooseHint.touch" : "turn.chooseHint.desktop"), "hint"));
            }
            else if (phase == TurnPhase.Moving) col.Add(L(T("turn.moving"), "label"));
            else if (phase == TurnPhase.PostMove || phase == TurnPhase.Skipped)
            {
                _endBtn = B(T(phase == TurnPhase.Skipped ? "turn.next" : "turn.end"), () => OnEndTurn?.Invoke(), "btn-primary");
                col.Add(_endBtn);
            }
            diceRow.Add(col);
            _turnFooter.Add(diceRow);
        }

        void RenderOverSummary()
        {
            var g = _game;
            var w = g.Winner();
            _turnBody.Add(L(T("over.title"), "title", "accent"));
            _turnBody.Add(L(SoloOrWinnerLine(), "label"));
            AddCareer(_turnBody, true);
            int place = 1;
            foreach (var c in g.Standings())
            {
                var row = Row();
                row.Add(L((place++).ToString(Loc.Culture), "standing-place"));
                row.Add(Swatch(c.Index));
                row.Add(L(c.Name, "label", "grow", "shrink"));
                row.Add(L(ScoreText(c), "accent"));
                _turnBody.Add(row);
            }
            _turnFooter.Add(B(T("over.results"), () => OnShowResults?.Invoke(), "btn-small"));
            _turnFooter.Add(B(T("over.rematch"), () => OnRematch?.Invoke(), "btn-primary"));
            _turnFooter.Add(B(T("over.again"), () => OnNewGame?.Invoke()));
        }

        string ScoreText(Company c) => _game.Settings.Mode == VictoryMode.Record
            ? F("over.points", c.RecordPoints)
            : Money.Fmt(c.NetWorth);

        /// <summary>«Соло»: за сколько раундов достигнута цель; иначе — кто победил.</summary>
        string SoloOrWinnerLine()
        {
            var g = _game;
            var m = Campaign.Of(g);
            if (m != null)
                return g.MissionRound > 0 ? F("over.missionDone", T("mis." + m.Id + ".title"), g.MissionRound)
                                          : F("over.missionFail", T("mis." + m.Id + ".title"));
            if (g.Settings.Mode != VictoryMode.Solo) return F("over.winner", g.Winner().Name);
            return g.SoloRound > 0 ? F("over.soloDone", g.SoloRound, Money.Fmt(Rules.SoloTarget))
                                   : F("over.soloFail", Money.Fmt(Rules.SoloTarget), g.Settings.Rounds);
        }

        /// <summary>Строка рекорда «Соло» / «Партии дня» для итогов (задаёт контроллер).</summary>
        public string SoloRecordLine;

        // ───────────────────────── итоги партии ─────────────────────────

        public void ShowGameOver(Action onRematch, Action onNewGame)
        {
            var g = _game;
            var box = Panel("modal", "modal-wide");
            var scroll = new ScrollView(ScrollViewMode.Vertical);
            scroll.AddToClassList("menu-scroll");
            box.Add(scroll);
            scroll.Add(L(T("over.title"), "event-title", "accent"));
            scroll.Add(L(SoloOrWinnerLine(), "title"));
            scroll.Add(L(T(g.Settings.Mode == VictoryMode.Capital ? "over.capital" : g.Settings.Mode == VictoryMode.Solo ? "over.solo" : "over.record"), "muted"));
            if (!string.IsNullOrEmpty(SoloRecordLine)) scroll.Add(L(SoloRecordLine, "accent"));
            AddCareer(scroll, false);
            int place = 1;
            foreach (var c in g.Standings())
            {
                var row = new VisualElement();
                row.AddToClassList("standing");
                var top = Row();
                top.Add(L((place++).ToString(Loc.Culture), "standing-place"));
                top.Add(Swatch(c.Index));
                top.Add(L(c.Name + (c.IsAI ? T("hud.aiTag") : ""), "label", "grow", "shrink"));
                top.Add(L(ScoreText(c), "accent", "standing-score"));
                row.Add(top);
                long cargo = c.Ships.SelectMany(s => s.Holds).Where(h => h != null).Sum(h => (long)h.Pay);
                row.Add(L(F("over.details1", Money.Fmt(c.Money), Money.Fmt(c.FleetValue), c.Delivered, c.DeliveredLate), "muted"));
                row.Add(L(F("over.details2", Money.Fmt(c.Revenue), Money.Fmt(c.Expenses), Money.Fmt(c.BestDelivery)), "muted"));
                if (c.Debt > 0 || c.InterestPaid > 0 || c.PremiumsPaid > 0)
                    row.Add(L(F("over.details3", Money.Fmt(c.Debt), Money.Fmt(c.InterestPaid), Money.Fmt(c.PremiumsPaid), Money.Fmt(c.InsurancePaidOut)), "muted"));
                if (g.TerminalCount(c) > 0 || c.TerminalIncome > 0 || c.HotTaken > 0)
                    row.Add(L(F("over.details4", g.TerminalCount(c), Money.Fmt(c.TerminalIncome), c.HotTaken), "muted"));
                if (cargo > 0) row.Add(L(F("over.undelivered", Money.Fmt(cargo)), "warn", "small"));
                scroll.Add(row);
            }
            if (g.Settings.Mode == VictoryMode.Record) scroll.Add(L(T("over.recordRule"), "hint"));
            VisualElement back = null;
            void Close() => back.RemoveFromHierarchy();
            var btns = Row("btn-row");
            btns.Add(B(T("over.map"), Close, "grow"));
            btns.Add(B(T("over.again"), () => { Close(); onNewGame?.Invoke(); }, "grow", "gap-left"));
            btns.Add(B(T("over.rematch"), () => { Close(); onRematch?.Invoke(); }, "btn-primary", "grow", "gap-left"));
            box.Add(btns);
            back = AddModal(box, Close);
        }

        // ───────────────────────── подписи на карте ─────────────────────────

        /// <summary>Подсказка по касанию (на телефоне нет наведения): показать на несколько секунд.</summary>
        public void ShowTapTip(string text, Vector2 screen, float seconds = 2.5f)
        {
            _tapTip = text; _tapPos = screen; _tipUntil = Time.unscaledTime + seconds;
        }
        string _tapTip;
        Vector2 _tapPos;

        public void UpdateMapOverlay(Camera cam, string tooltip, Vector2 tooltipScreen)
        {
            if (_game == null || _root.panel == null) { if (_tooltip != null) _tooltip.style.display = DisplayStyle.None; return; }
            float size = cam.orthographicSize;
            UpdateHazardIcons(cam);
            UpdateShipOverlay(cam);
            UpdatePortMarkers(cam);
            UpdateGuide(cam);
            for (int p = 0; p < WorldData.Ports.Length; p++)
            {
                if (!_portLabels.TryGetValue(p, out var lab)) continue;
                var n = _game.Map.Nodes[_game.Map.PortNode[p]];
                Vector2 world = MapView.NearCam(MapView.ToWorld(n.Lon, n.Lat)) + new Vector2(0, -0.22f);
                var pos = RuntimePanelUtils.CameraTransformWorldToPanel(_root.panel, world, cam);
                bool hot = HotPorts.Contains(p);
                bool show = hot || size < 6.5f || WorldData.Ports[p].Size >= 3;
                lab.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;
                lab.EnableInClassList("port-hot", hot);
                lab.style.left = pos.x;
                lab.style.top = pos.y;
                lab.style.color = _game.PortClosed(p) ? Palette.Danger : hot ? Palette.Accent : new Color(1f, 0.89f, 0.7f);
            }

            if (string.IsNullOrEmpty(tooltip) && _tapTip != null && Time.unscaledTime < _tipUntil)
            {
                tooltip = _tapTip; tooltipScreen = _tapPos;
            }
            if (string.IsNullOrEmpty(tooltip)) _tooltip.style.display = DisplayStyle.None;
            else
            {
                var p = RuntimePanelUtils.ScreenToPanel(_root.panel, new Vector2(tooltipScreen.x, Screen.height - tooltipScreen.y));
                _tooltip.text = tooltip;
                _tooltip.style.display = DisplayStyle.Flex;
                float w = _root.layout.width;
                // Не даём подсказке уйти за правый край.
                float x = p.x + 16;
                if (!float.IsNaN(w) && x > w - 260) x = Mathf.Max(8, p.x - 260);
                _tooltip.style.left = x;
                _tooltip.style.top = p.y + 12;
            }
        }
    }
}
