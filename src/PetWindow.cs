using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using WinForms = System.Windows.Forms;

namespace GeminiDesktopPet
{
    public enum PetActionState
    {
        Idle = 0,
        RunLeft = 1,
        RunRight = 2,
        DragKick = 3,
        Think = 4,
        Sleep = 5
    }

    internal class SpriteAnimation
    {
        public BitmapSource[] Frames;
        public int FrameCount { get { return Frames != null ? Frames.Length : 0; } }
    }

    internal class SparkleParticle
    {
        public UIElement Element;
        public double X;
        public double Y;
        public double Vx;
        public double Vy;
        public double Life;
        public double MaxLife;
        public double Size;
    }

    /// <summary>
    /// Frameless transparent WPF desktop pet window with a high-FPS (24-60fps) multi-frame
    /// sprite animation engine, directional drag-to-run physics (drag left -> run left,
    /// drag right -> run right, lift/hold -> kick legs in midair), autonomous desktop patrol,
    /// Chibi / Normal / Mini form switching, sparkle FX, live Antigravity activity pill,
    /// global hotkey (Alt+G), and Windows system tray icon.
    /// </summary>
    public class PetWindow : Window
    {
        private const int HOTKEY_ID = 0x4750;
        private const uint MOD_ALT = 0x0001;
        private const uint VK_G = 0x47;
        private const int WM_HOTKEY = 0x0312;

        [DllImport("user32.dll")]
        private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

        [DllImport("user32.dll")]
        private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

        [DllImport("user32.dll")]
        private static extern bool GetCursorPos(out POINT lpPoint);

        [StructLayout(LayoutKind.Sequential)]
        private struct POINT
        {
            public int X;
            public int Y;
        }

        private readonly AntigravityClient _client;
        private readonly PetConfig _config;
        private readonly ChatBubbleWindow _chatWindow;
        private readonly WindowSurfaceTracker _surfaceTracker = new WindowSurfaceTracker();
        private readonly Dictionary<string, BitmapImage> _staticSprites = new Dictionary<string, BitmapImage>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, SpriteAnimation> _animations = new Dictionary<string, SpriteAnimation>(StringComparer.OrdinalIgnoreCase);
        private readonly List<SparkleParticle> _particles = new List<SparkleParticle>();
        private readonly Random _rng = new Random();

        private Canvas _rootCanvas;
        private Canvas _particleCanvas;
        private Grid _petHost;
        private Image _petImage;
        private ScaleTransform _imageFlipTransform;
        private Grid _miniOrb;
        private ScaleTransform _scaleTransform;
        private RotateTransform _rotateTransform;
        private TranslateTransform _translateTransform;
        private Ellipse _statusBadgeDot;

        // Sleek floating hover toolbar right on the pet (Gravity/Float toggle + Form toggle)
        private Border _hoverBar;
        private Button _hoverGravityBtn;
        private Button _hoverFormBtn;
        private double _hoverBarOpacity;
        private bool _isPointerOverPet;

        // Floating toast / activity pill above the pet
        private Border _toastPill;
        private TextBlock _toastText;
        private DateTime _toastExpireUtc = DateTime.MinValue;
        private string _activityPillText = "";

        private PetForm _currentForm;
        private PetActionState _currentAction = PetActionState.Idle;
        private AntigravityStatus _lastStatus;
        private bool _isChatThinking;

        // Gravity & window-top landing state
        private double _velY;
        private bool _isFalling;
        private IntPtr _standingHwnd = IntPtr.Zero;
        private Rect _standingWinRect = Rect.Empty;
        private bool _isGrounded;

        // High-FPS animation playback cursor
        private double _animTimeAcc;
        private int _lastRenderedFrameIndex = -1;
        private string _lastRenderedAnimKey = "";
        private int _facingDir = -1; // -1 = left (native sprite sheet facing), +1 = right (mirrored)

        // Drag & directional run physics state
        private bool _isMouseDown;
        private bool _isDragging;
        private Point _mouseDownScreen;
        private Point _windowStartPos;
        private Point _lastDragScreen;
        private DateTime _lastClickUtc = DateTime.MinValue;

        private double _dragVelX;
        private double _dragVelY;
        private double _runHoldTimer;      // Keeps running animation smoothly for 0.22s during small pauses
        private double _coastVelX;         // Gentle inertia coast right after releasing from a sprint
        private double _coastTimer;

        // Autonomous Dot-style desktop patrol state
        private bool _isPatrolling;
        private double _patrolTargetX;
        private double _patrolSpeed;
        private double _nextPatrolCountdown = 9.0;

        private Stopwatch _clock = new Stopwatch();
        private double _lastFrameSec;
        private double _dragAngle;
        private double _dragAngleVel;
        private double _squashX = 1.0;
        private double _squashY = 1.0;
        private double _morphScale = 1.0;
        private double _sparkleCooldown;
        private double _idleSparkleTimer;

        private DispatcherTimer _healthTimer;
        private WinForms.NotifyIcon _trayIcon;
        private HwndSource _hwndSource;
        private bool _isClosing;

        private static readonly string[] DragRunLinesZh = new string[]
        {
            "冲呀！星光全速奔跑 ✦",
            "等等我，跑起来啦~",
            "咻——失重疾走中！",
            "跟上鼠标的速度啦 ✦"
        };

        private static readonly string[] DragRunLinesEn = new string[]
        {
            "Starlight sprint, full speed! ✦",
            "Wait for me, I'm running~",
            "Whoosh — zero-G dash!",
            "Keeping up with your cursor! ✦"
        };

        private static readonly string[] DragKickLinesZh = new string[]
        {
            "哇！轻点拎呀~ ✦",
            "脚脚悬空啦~",
            "失重漂浮中~"
        };

        private static readonly string[] DragKickLinesEn = new string[]
        {
            "Whoa, easy there! ✦",
            "My feet are dangling~",
            "Floating in zero-G~"
        };

        private static string[] GetDragRunLines()
        {
            return PetI18n.IsZh ? DragRunLinesZh : DragRunLinesEn;
        }

        private static string[] GetDragKickLines()
        {
            return PetI18n.IsZh ? DragKickLinesZh : DragKickLinesEn;
        }

        public PetWindow(AntigravityClient client, PetConfig config)
        {
            _client = client;
            _config = config;
            _currentForm = _config.GetPetForm();

            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            Topmost = _config.AlwaysOnTop;

            LoadAllAssets();
            BuildUi();

            _chatWindow = new ChatBubbleWindow(_client, _config);
            _chatWindow.FormSwitchRequested += delegate(PetForm form)
            {
                SwitchForm(form, true);
            };
            _chatWindow.GravityToggleRequested += delegate
            {
                ToggleGravityMode();
            };
            _chatWindow.LanguageToggleRequested += delegate
            {
                SetLanguage(PetI18n.IsZh ? "en" : "zh");
            };
            _chatWindow.ThinkingStateChanged += delegate(bool thinking)
            {
                _isChatThinking = thinking;
                UpdateVisualAction(true);
            };
            _chatWindow.ReconnectRequested += delegate
            {
                CheckAntigravityStatusNow(true);
            };

            ApplyFormLayout(false);
            RestoreOrDefaultPosition();
            SetupTrayIcon();

            Loaded += OnWindowLoaded;
            Closing += OnWindowClosing;

            _clock.Start();
            CompositionTarget.Rendering += OnFrameUpdate;

            _healthTimer = new DispatcherTimer();
            _healthTimer.Interval = TimeSpan.FromSeconds(4.0);
            _healthTimer.Tick += delegate { CheckAntigravityStatusNow(false); };
            _healthTimer.Start();
        }

        private string FindSpriteFile(string fileName)
        {
            string baseDir = AppDomain.CurrentDomain.BaseDirectory;
            string[] searchDirs = new string[]
            {
                System.IO.Path.Combine(baseDir, "sprites"),
                System.IO.Path.Combine(baseDir, "..", "sprites"),
                System.IO.Path.Combine(baseDir, "assets")
            };

            foreach (string dir in searchDirs)
            {
                string path = System.IO.Path.Combine(dir, fileName);
                if (File.Exists(path)) return path;
            }
            return null;
        }

        private void LoadAllAssets()
        {
            // 1. Load static fallback & think/sleep sprites
            string[] staticNames = new string[]
            {
                "chibi_idle", "chibi_drag", "chibi_think", "chibi_sleep",
                "normal_idle", "normal_drag", "normal_think", "normal_sleep"
            };

            foreach (string name in staticNames)
            {
                string path = FindSpriteFile(name + ".png");
                if (path != null)
                {
                    try
                    {
                        BitmapImage bmp = new BitmapImage();
                        bmp.BeginInit();
                        bmp.CacheOption = BitmapCacheOption.OnLoad;
                        bmp.UriSource = new Uri(path, UriKind.Absolute);
                        bmp.EndInit();
                        bmp.Freeze();
                        _staticSprites[name] = bmp;
                    }
                    catch { }
                }
            }

            // 2. Load high-FPS multi-frame horizontal sprite sheets
            LoadSpriteSheet("chibi_run", "chibi_run_sheet.png", 24);
            LoadSpriteSheet("normal_run", "normal_run_sheet.png", 24);
            LoadSpriteSheet("chibi_kick", "chibi_kick_sheet.png", 16);
            LoadSpriteSheet("normal_kick", "normal_kick_sheet.png", 16);
            LoadSpriteSheet("chibi_idle", "chibi_idle_sheet.png", 16);
            LoadSpriteSheet("normal_idle", "normal_idle_sheet.png", 16);
        }

        private void LoadSpriteSheet(string key, string fileName, int frameCount)
        {
            string path = FindSpriteFile(fileName);
            if (path == null) return;

            try
            {
                BitmapImage sheet = new BitmapImage();
                sheet.BeginInit();
                sheet.CacheOption = BitmapCacheOption.OnLoad;
                sheet.UriSource = new Uri(path, UriKind.Absolute);
                sheet.EndInit();
                sheet.Freeze();

                int cellW = sheet.PixelWidth / frameCount;
                int cellH = sheet.PixelHeight;
                if (cellW <= 0 || cellH <= 0) return;

                BitmapSource[] frames = new BitmapSource[frameCount];
                for (int i = 0; i < frameCount; i++)
                {
                    CroppedBitmap cb = new CroppedBitmap(sheet, new Int32Rect(i * cellW, 0, cellW, cellH));
                    cb.Freeze();
                    frames[i] = cb;
                }

                _animations[key] = new SpriteAnimation { Frames = frames };
            }
            catch
            {
            }
        }

        private void BuildUi()
        {
            _rootCanvas = new Canvas();
            _rootCanvas.Background = Brushes.Transparent;

            _particleCanvas = new Canvas();
            _particleCanvas.IsHitTestVisible = false;
            _rootCanvas.Children.Add(_particleCanvas);

            // Floating toast / Dot-style activity pill at top
            _toastPill = new Border();
            _toastPill.CornerRadius = new CornerRadius(12);
            _toastPill.Background = new SolidColorBrush(Color.FromArgb(228, 22, 24, 48));
            _toastPill.BorderBrush = new SolidColorBrush(Color.FromArgb(165, 162, 138, 255));
            _toastPill.BorderThickness = new Thickness(1);
            _toastPill.Padding = new Thickness(10, 4, 10, 4);
            _toastPill.IsHitTestVisible = false;
            _toastPill.Visibility = Visibility.Collapsed;
            _toastPill.Effect = new DropShadowEffect
            {
                Color = Color.FromRgb(18, 12, 42),
                BlurRadius = 10,
                ShadowDepth = 2,
                Opacity = 0.55
            };
            _toastText = new TextBlock
            {
                Foreground = new SolidColorBrush(Color.FromRgb(238, 234, 255)),
                FontSize = 11.5,
                FontFamily = new FontFamily("Microsoft YaHei UI, Segoe UI")
            };
            _toastPill.Child = _toastText;
            _rootCanvas.Children.Add(_toastPill);

            // Pet container with physics transform group
            _petHost = new Grid();
            _petHost.Background = Brushes.Transparent;
            _petHost.Cursor = Cursors.Hand;
            _petHost.RenderTransformOrigin = new Point(0.5, 0.5);

            _scaleTransform = new ScaleTransform(1.0, 1.0);
            _rotateTransform = new RotateTransform(0.0);
            _translateTransform = new TranslateTransform(0.0, 0.0);

            TransformGroup tg = new TransformGroup();
            tg.Children.Add(_scaleTransform);
            tg.Children.Add(_rotateTransform);
            tg.Children.Add(_translateTransform);
            _petHost.RenderTransform = tg;

            _petImage = new Image();
            _petImage.Stretch = Stretch.Uniform;
            _petImage.RenderTransformOrigin = new Point(0.5, 0.5);
            _imageFlipTransform = new ScaleTransform(1.0, 1.0);
            _petImage.RenderTransform = _imageFlipTransform;
            RenderOptions.SetBitmapScalingMode(_petImage, BitmapScalingMode.HighQuality);
            _petImage.Effect = new DropShadowEffect
            {
                Color = Color.FromRgb(26, 16, 62),
                BlurRadius = 14,
                ShadowDepth = 3,
                Opacity = 0.42
            };
            _petHost.Children.Add(_petImage);

            // Mini Mode: glowing 4-pointed Gemini cosmic star orb (like ChatGPT Pet Mini Mode)
            _miniOrb = BuildMiniOrb();
            _miniOrb.Visibility = Visibility.Collapsed;
            _petHost.Children.Add(_miniOrb);

            // Subtle live status indicator dot on bottom-right of pet
            _statusBadgeDot = new Ellipse
            {
                Width = 10,
                Height = 10,
                Fill = new SolidColorBrush(Color.FromRgb(251, 191, 36)),
                Stroke = new SolidColorBrush(Color.FromRgb(16, 17, 34)),
                StrokeThickness = 1.8,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(0, 0, 12, 12),
                IsHitTestVisible = false
            };
            _petHost.Children.Add(_statusBadgeDot);

            _petHost.MouseLeftButtonDown += OnPetMouseDown;
            _petHost.MouseMove += OnPetMouseMove;
            _petHost.MouseLeftButtonUp += OnPetMouseUp;
            _petHost.MouseRightButtonUp += OnPetRightClick;
            _petHost.MouseWheel += OnPetMouseWheel;

            _rootCanvas.Children.Add(_petHost);

            // Sleek floating hover quick-pill (1-click Gravity/Float + Form toggle right on the pet!)
            BuildHoverQuickBar();
            _rootCanvas.Children.Add(_hoverBar);

            MouseEnter += delegate { _isPointerOverPet = true; };
            MouseLeave += delegate { _isPointerOverPet = false; };

            Content = _rootCanvas;
        }

        private void BuildHoverQuickBar()
        {
            _hoverBar = new Border
            {
                CornerRadius = new CornerRadius(11),
                Background = new SolidColorBrush(Color.FromArgb(220, 18, 20, 42)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(150, 148, 130, 255)),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(4, 2, 4, 2),
                Opacity = 0,
                Visibility = Visibility.Collapsed,
                Effect = new DropShadowEffect
                {
                    Color = Color.FromRgb(12, 8, 32),
                    BlurRadius = 8,
                    ShadowDepth = 2,
                    Opacity = 0.55
                }
            };

            StackPanel sp = new StackPanel { Orientation = Orientation.Horizontal };

            _hoverGravityBtn = MakeMiniHoverButton(PetI18n.T("⬇ Gravity", "⬇ 重力"), Color.FromRgb(58, 118, 212), delegate
            {
                ToggleGravityMode();
            });
            _hoverFormBtn = MakeMiniHoverButton(PetI18n.T("Form", "大/小"), Color.FromRgb(78, 72, 138), delegate
            {
                PetForm next = _currentForm == PetForm.Chibi ? PetForm.Normal : PetForm.Chibi;
                SwitchForm(next, true);
            });
            _hoverFormBtn.Margin = new Thickness(4, 0, 0, 0);

            sp.Children.Add(_hoverGravityBtn);
            sp.Children.Add(_hoverFormBtn);
            _hoverBar.Child = sp;

            UpdateGravityUi();
        }

        private static Button MakeMiniHoverButton(string text, Color bg, Action onClick)
        {
            Button btn = new Button
            {
                Content = text,
                Background = new SolidColorBrush(bg),
                Foreground = Brushes.White,
                BorderThickness = new Thickness(0),
                FontSize = 10.5,
                FontFamily = new FontFamily("Microsoft YaHei UI, Segoe UI"),
                Padding = new Thickness(7, 2, 7, 2),
                Cursor = Cursors.Hand
            };

            ControlTemplate tpl = new ControlTemplate(typeof(Button));
            FrameworkElementFactory bd = new FrameworkElementFactory(typeof(Border));
            bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(8));
            bd.SetBinding(Border.BackgroundProperty, new System.Windows.Data.Binding("Background") { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
            bd.SetBinding(Border.PaddingProperty, new System.Windows.Data.Binding("Padding") { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
            FrameworkElementFactory cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            cp.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            bd.AppendChild(cp);
            tpl.VisualTree = bd;
            btn.Template = tpl;

            btn.Click += delegate(object s, RoutedEventArgs ev)
            {
                ev.Handled = true;
                onClick();
            };
            return btn;
        }

        public void ToggleGravityMode()
        {
            _config.EnableGravity = !_config.EnableGravity;
            _config.Save();
            UpdateGravityUi();

            if (!_config.EnableGravity)
            {
                // Switched to Antigravity Float Mode! Give a cute upward cosmic lift!
                _velY = 0;
                _isFalling = false;
                _isGrounded = false;
                _standingHwnd = IntPtr.Zero;
                Top = ClampToWorkAreaY(Top - 22.0);
                SavePosition();
                SpawnSparkleBurst(12);
                ShowToast(PetI18n.T("🪐 Antigravity Float ON (Zero-G) ✦", "🪐 反重力悬浮开启（不受重力）✦"), 2.6);
            }
            else
            {
                // Restored Gravity Mode! Let her drop onto the nearest window top or taskbar!
                _velY = 40.0;
                _standingHwnd = IntPtr.Zero;
                _surfaceTracker.RefreshIfNeeded(this, true);
                ShowToast(PetI18n.T("⬇ Gravity Mode ON (lands on windows & taskbar)", "⬇ 重力模式开启（可落脚窗口/桌面）"), 2.6);
            }
            UpdateVisualAction(false);
        }

        private void UpdateGravityUi()
        {
            if (_hoverGravityBtn != null)
            {
                if (_config.EnableGravity)
                {
                    _hoverGravityBtn.Content = PetI18n.T("⬇ Gravity", "⬇ 重力");
                    _hoverGravityBtn.Background = new SolidColorBrush(Color.FromRgb(58, 118, 212));
                    _hoverGravityBtn.ToolTip = PetI18n.T(
                        "Gravity Mode (lands on windows & taskbar) — Click to float",
                        "当前：受重力影响（可站在窗口/桌面底端）— 点击切换悬浮");
                }
                else
                {
                    _hoverGravityBtn.Content = PetI18n.T("🪐 Float", "🪐 悬浮");
                    _hoverGravityBtn.Background = new SolidColorBrush(Color.FromRgb(142, 92, 246));
                    _hoverGravityBtn.ToolTip = PetI18n.T(
                        "Antigravity Float (Zero-G) — Click to restore gravity",
                        "当前：反重力悬浮（不受重力）— 点击恢复重力");
                }
            }
            if (_hoverFormBtn != null)
            {
                _hoverFormBtn.Content = PetI18n.T("Form", "大/小");
                _hoverFormBtn.ToolTip = PetI18n.T("Toggle Chibi / Full form", "切换 小Gemini / 大Gemini 形态");
            }
            if (_hoverBar != null && Width > 0)
            {
                _hoverBar.Measure(new Size(Width, 40));
                double barW = _hoverBar.DesiredSize.Width;
                if (barW > 40)
                {
                    Canvas.SetLeft(_hoverBar, Math.Max(4, (Width - barW) * 0.5));
                }
            }
            if (_chatWindow != null)
            {
                _chatWindow.UpdateGravityButton(_config.EnableGravity);
            }
        }

        private Grid BuildMiniOrb()
        {
            Grid g = new Grid { Width = 62, Height = 62 };

            Ellipse halo = new Ellipse
            {
                Width = 60,
                Height = 60,
                Fill = new RadialGradientBrush(
                    Color.FromArgb(240, 26, 26, 58),
                    Color.FromArgb(225, 62, 46, 128)),
                Stroke = new LinearGradientBrush(
                    Color.FromRgb(144, 122, 255),
                    Color.FromRgb(245, 168, 255),
                    45.0),
                StrokeThickness = 2.0
            };
            halo.Effect = new DropShadowEffect
            {
                Color = Color.FromRgb(142, 112, 255),
                BlurRadius = 16,
                ShadowDepth = 0,
                Opacity = 0.75
            };
            g.Children.Add(halo);

            System.Windows.Shapes.Path star = new System.Windows.Shapes.Path
            {
                Data = Geometry.Parse("M 31,12 Q 33,29 50,31 Q 33,33 31,50 Q 29,33 12,31 Q 29,29 31,12 Z"),
                Fill = new LinearGradientBrush(
                    Color.FromRgb(186, 212, 255),
                    Color.FromRgb(255, 198, 245),
                    45.0),
                Stroke = Brushes.White,
                StrokeThickness = 0.6
            };
            g.Children.Add(star);

            return g;
        }

        private void OnWindowLoaded(object sender, RoutedEventArgs e)
        {
            try
            {
                IntPtr handle = new WindowInteropHelper(this).Handle;
                _hwndSource = HwndSource.FromHwnd(handle);
                if (_hwndSource != null)
                {
                    _hwndSource.AddHook(WndProc);
                    RegisterHotKey(handle, HOTKEY_ID, MOD_ALT, VK_G);
                }
            }
            catch { }

            CheckAntigravityStatusNow(false);
            ShowToast(PetI18n.T("High-FPS animations ready! Drag me left or right to run ✦", "高帧率动画已就绪！拖着我左右跑试试吧 ✦"), 3.4);
        }

        private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == WM_HOTKEY && wParam.ToInt32() == HOTKEY_ID)
            {
                if (!IsVisible) Show();
                Activate();
                ToggleChatWindow();
                handled = true;
            }
            return IntPtr.Zero;
        }

        public void OnExternalSessionHandoff(string lsAddress, string csrfToken, string appDataDir, string agentApiExe)
        {
            Dispatcher.BeginInvoke(new Action(delegate
            {
                _client.UpdateConnection(lsAddress, csrfToken, appDataDir, agentApiExe);
                ShowToast(PetI18n.T("Connected to Antigravity ✦", "已连接到反重力 Antigravity ✦"), 3.0);
                SpawnSparkleBurst(10);
                CheckAntigravityStatusNow(true);
            }));
        }

        private async void CheckAntigravityStatusNow(bool notifyOnOffline)
        {
            AntigravityStatus status = await _client.CheckStatusAsync(_config.MonitorActivity);
            AntigravityConnectionState prevState = _lastStatus != null ? _lastStatus.State : AntigravityConnectionState.OfflineNoSession;
            _lastStatus = status;

            _chatWindow.UpdateAntigravityStatus(status);

            bool isOnline = status.State == AntigravityConnectionState.OnlineIdle ||
                            status.State == AntigravityConnectionState.OnlineBusy;

            if (isOnline)
            {
                _statusBadgeDot.Fill = status.State == AntigravityConnectionState.OnlineBusy
                    ? new SolidColorBrush(Color.FromRgb(192, 138, 255))
                    : new SolidColorBrush(Color.FromRgb(74, 222, 128));

                if (status.State == AntigravityConnectionState.OnlineBusy && !string.IsNullOrEmpty(status.ActiveSummary))
                {
                    _activityPillText = "✦ " + status.ActiveSummary;
                }
                else
                {
                    if (prevState == AntigravityConnectionState.OnlineBusy && !_isChatThinking)
                    {
                        ShowToast(PetI18n.T("Antigravity finished its task! ✦", "反重力任务完成啦 ✦"), 2.8);
                        SpawnSparkleBurst(8);
                    }
                    _activityPillText = "";
                }
            }
            else
            {
                _statusBadgeDot.Fill = new SolidColorBrush(Color.FromRgb(251, 191, 36));
                _activityPillText = "";
                if (notifyOnOffline)
                {
                    ShowToast(PetI18n.T("Antigravity is offline~", "反重力未运行哦~"), 2.6);
                }
            }

            UpdateVisualAction(false);
        }

        private void UpdateVisualAction(bool forceRefresh)
        {
            PetActionState next;

            if (_isDragging)
            {
                if (_runHoldTimer > 0)
                {
                    next = _facingDir < 0 ? PetActionState.RunLeft : PetActionState.RunRight;
                }
                else
                {
                    next = PetActionState.DragKick;
                }
            }
            else if (_isFalling)
            {
                next = PetActionState.DragKick;
            }
            else if (_coastTimer > 0)
            {
                next = _facingDir < 0 ? PetActionState.RunLeft : PetActionState.RunRight;
            }
            else if (_isPatrolling)
            {
                next = _facingDir < 0 ? PetActionState.RunLeft : PetActionState.RunRight;
            }
            else if (_isChatThinking || (_lastStatus != null && _lastStatus.State == AntigravityConnectionState.OnlineBusy))
            {
                next = PetActionState.Think;
            }
            else if (_lastStatus != null &&
                     _lastStatus.State != AntigravityConnectionState.OnlineIdle &&
                     _lastStatus.State != AntigravityConnectionState.OnlineBusy)
            {
                next = PetActionState.Sleep;
            }
            else
            {
                next = PetActionState.Idle;
            }

            if (next != _currentAction || forceRefresh || _petImage.Source == null)
            {
                bool wasRunning = (_currentAction == PetActionState.RunLeft || _currentAction == PetActionState.RunRight);
                bool nowRunning = (next == PetActionState.RunLeft || next == PetActionState.RunRight);
                _currentAction = next;

                if (!wasRunning || !nowRunning)
                {
                    _animTimeAcc = 0;
                    _lastRenderedFrameIndex = -1;
                }
                RenderCurrentAnimationFrame(0);
            }
        }

        private void RenderCurrentAnimationFrame(double dt)
        {
            if (_currentForm == PetForm.Mini)
            {
                _petImage.Visibility = Visibility.Collapsed;
                _miniOrb.Visibility = Visibility.Visible;
                return;
            }

            _miniOrb.Visibility = Visibility.Collapsed;
            _petImage.Visibility = Visibility.Visible;

            string prefix = _currentForm == PetForm.Normal ? "normal_" : "chibi_";
            string animKey = null;
            string staticFallback = prefix + "idle";
            double targetFps = Math.Max(12, _config.AnimationFps);

            // Mirror horizontally when running RIGHT (native run sheet faces LEFT)
            bool mirrorHorizontal = (_currentAction == PetActionState.RunRight);
            _imageFlipTransform.ScaleX = mirrorHorizontal ? -1.0 : 1.0;

            if (_currentAction == PetActionState.RunLeft || _currentAction == PetActionState.RunRight)
            {
                animKey = prefix + "run";
                staticFallback = prefix + "drag";

                // Scale running FPS dynamically with movement speed (smooth 16fps jog -> 42fps sprint!)
                double speedPx = _isDragging
                    ? Math.Abs(_dragVelX)
                    : (_coastTimer > 0 ? Math.Abs(_coastVelX) : _patrolSpeed);
                double speedBoost = Math.Max(0.75, Math.Min(1.75, 0.72 + speedPx / 460.0));
                targetFps = _config.AnimationFps * speedBoost;
            }
            else if (_currentAction == PetActionState.DragKick)
            {
                animKey = prefix + "kick";
                staticFallback = prefix + "drag";
                targetFps = Math.Max(16, _config.AnimationFps * 0.95);
            }
            else if (_currentAction == PetActionState.Idle)
            {
                animKey = prefix + "idle";
                staticFallback = prefix + "idle";
                targetFps = Math.Max(12, _config.AnimationFps * 0.65);
            }
            else if (_currentAction == PetActionState.Think)
            {
                staticFallback = prefix + "think";
            }
            else if (_currentAction == PetActionState.Sleep)
            {
                staticFallback = prefix + "sleep";
            }

            SpriteAnimation anim;
            if (animKey != null && _animations.TryGetValue(animKey, out anim) && anim.FrameCount > 0)
            {
                _animTimeAcc += dt * targetFps;
                int frameIndex = ((int)Math.Floor(_animTimeAcc)) % anim.FrameCount;
                if (frameIndex < 0) frameIndex = 0;

                if (animKey != _lastRenderedAnimKey || frameIndex != _lastRenderedFrameIndex)
                {
                    _petImage.Source = anim.Frames[frameIndex];
                    _lastRenderedAnimKey = animKey;
                    _lastRenderedFrameIndex = frameIndex;
                }
                return;
            }

            // Static fallback for Think / Sleep
            if (staticFallback != _lastRenderedAnimKey)
            {
                BitmapImage bmp;
                if (!_staticSprites.TryGetValue(staticFallback, out bmp))
                {
                    _staticSprites.TryGetValue(prefix + "idle", out bmp);
                }
                if (bmp != null)
                {
                    _petImage.Source = bmp;
                    _lastRenderedAnimKey = staticFallback;
                    _lastRenderedFrameIndex = 0;
                }
            }
        }

        public void SwitchForm(PetForm newForm, bool animate)
        {
            if (_currentForm == newForm && !animate) return;

            double oldCenterX = Left + Width * 0.5;
            double oldBottomY = Top + Height;

            _isPatrolling = false;
            _currentForm = newForm;
            _config.SetPetForm(newForm);
            _config.Save();
            _chatWindow.UpdateFormHighlights(newForm);

            ApplyFormLayout(animate);

            Left = ClampToWorkAreaX(oldCenterX - Width * 0.5);
            Top = ClampToWorkAreaY(oldBottomY - Height);
            SavePosition();

            if (animate)
            {
                _morphScale = 0.52;
                SpawnSparkleBurst(14);
                string label = newForm == PetForm.Chibi ? PetI18n.T("Form: Chibi Gemini ✦", "变身：小Gemini (Q版) ✦")
                             : newForm == PetForm.Normal ? PetI18n.T("Form: Full Gemini ✦", "变身：大Gemini (正常版) ✦")
                             : PetI18n.T("Form: Mini Star Orb ✦", "切换：迷你星标模式 ✦");
                ShowToast(label, 2.2);
            }
        }

        private void ApplyFormLayout(bool keepSprites)
        {
            double scale = _config.Scale;
            double petW;
            double petH;

            if (_currentForm == PetForm.Mini)
            {
                petW = 68 * scale;
                petH = 68 * scale;
            }
            else if (_currentForm == PetForm.Normal)
            {
                petW = 240 * scale;
                petH = 305 * scale;
            }
            else
            {
                petW = 195 * scale;
                petH = 215 * scale;
            }

            double padX = 56;
            double padTop = 44;
            double padBottom = 26;

            Width = petW + padX * 2;
            Height = petH + padTop + padBottom;

            _rootCanvas.Width = Width;
            _rootCanvas.Height = Height;
            _particleCanvas.Width = Width;
            _particleCanvas.Height = Height;

            _petHost.Width = petW;
            _petHost.Height = petH;
            Canvas.SetLeft(_petHost, padX);
            Canvas.SetTop(_petHost, padTop);

            _miniOrb.Width = Math.Max(46, Math.Min(petW, petH) * 0.88);
            _miniOrb.Height = _miniOrb.Width;

            if (_hoverBar != null)
            {
                _hoverBar.Measure(new Size(Width, 40));
                double barW = _hoverBar.DesiredSize.Width;
                if (barW < 60) barW = 112;
                Canvas.SetLeft(_hoverBar, Math.Max(4, (Width - barW) * 0.5));
                Canvas.SetTop(_hoverBar, padTop + petH - 6);
            }

            _lastRenderedAnimKey = "";
            _lastRenderedFrameIndex = -1;
            UpdateVisualAction(true);
        }

        private double GetFootOffsetInWindow()
        {
            // Bottom of her visible boots inside the window coordinate frame
            double padTop = Canvas.GetTop(_petHost);
            double footInset = _currentForm == PetForm.Mini ? 8.0 : (_petHost.Height * 0.08);
            return padTop + _petHost.Height - footInset;
        }

        private double GetFootCenterX()
        {
            return Left + Width * 0.5;
        }

        private double GetFootScreenY()
        {
            return Top + GetFootOffsetInWindow();
        }

        private void SetFootScreenY(double targetFootY)
        {
            Top = targetFootY - GetFootOffsetInWindow();
        }

        private void RestoreOrDefaultPosition()
        {
            Rect work = SystemParameters.WorkArea;
            if (_config.Left >= 0 && _config.Top >= 0)
            {
                Left = ClampToWorkAreaX(_config.Left);
                Top = ClampToWorkAreaY(_config.Top);
            }
            else
            {
                Left = work.Right - Width - 18;
                Top = work.Bottom - Height - 14;
            }
        }

        private void SavePosition()
        {
            _config.Left = Left;
            _config.Top = Top;
            _config.Save();
        }

        private double ClampToWorkAreaX(double x)
        {
            Rect work = SystemParameters.WorkArea;
            double minX = work.Left - 30;
            double maxX = work.Right - Width + 30;
            return Math.Max(minX, Math.Min(maxX, x));
        }

        private double ClampToWorkAreaY(double y)
        {
            Rect work = SystemParameters.WorkArea;
            double minY = work.Top - 20;
            double maxY = work.Bottom - Height + 20;
            return Math.Max(minY, Math.Min(maxY, y));
        }

        private static Point GetCursorScreenDip(Visual visual)
        {
            POINT pt;
            GetCursorPos(out pt);
            PresentationSource src = PresentationSource.FromVisual(visual);
            if (src != null && src.CompositionTarget != null)
            {
                Matrix m = src.CompositionTarget.TransformFromDevice;
                return m.Transform(new Point(pt.X, pt.Y));
            }
            return new Point(pt.X, pt.Y);
        }

        private void OnPetMouseDown(object sender, MouseButtonEventArgs e)
        {
            _isMouseDown = true;
            _isDragging = false;
            _isPatrolling = false;
            _isFalling = false;
            _velY = 0;
            _standingHwnd = IntPtr.Zero;
            _coastTimer = 0;
            _dragVelX = 0;
            _dragVelY = 0;
            _runHoldTimer = 0;

            _mouseDownScreen = GetCursorScreenDip(this);
            _lastDragScreen = _mouseDownScreen;
            _windowStartPos = new Point(Left, Top);
            _petHost.CaptureMouse();
            e.Handled = true;
        }

        private void OnPetMouseMove(object sender, MouseEventArgs e)
        {
            if (!_isMouseDown) return;

            Point cur = GetCursorScreenDip(this);
            double totalDx = cur.X - _mouseDownScreen.X;
            double totalDy = cur.Y - _mouseDownScreen.Y;

            if (!_isDragging && (Math.Abs(totalDx) > 4 || Math.Abs(totalDy) > 4))
            {
                _isDragging = true;
                _chatWindow.HideSmooth();

                if (Math.Abs(totalDx) >= Math.Abs(totalDy) * 0.75)
                {
                    _facingDir = totalDx < 0 ? -1 : 1;
                    _runHoldTimer = 0.25;
                    string[] lines = GetDragRunLines();
                    ShowToast(lines[_rng.Next(lines.Length)], 1.5);
                }
                else
                {
                    string[] lines = GetDragKickLines();
                    ShowToast(lines[_rng.Next(lines.Length)], 1.5);
                }
                UpdateVisualAction(true);
            }

            if (_isDragging)
            {
                double stepDx = cur.X - _lastDragScreen.X;
                double stepDy = cur.Y - _lastDragScreen.Y;
                _lastDragScreen = cur;

                Left = _windowStartPos.X + totalDx;
                Top = _windowStartPos.Y + totalDy;

                // Estimate instantaneous cursor speed (px/sec assuming ~60Hz mouse packets)
                double instVx = stepDx * 60.0;
                double instVy = stepDy * 60.0;
                _dragVelX = _dragVelX * 0.62 + instVx * 0.38;
                _dragVelY = _dragVelY * 0.62 + instVy * 0.38;

                // Directional drag-to-run detection!
                // Dragging left -> RunLeft; dragging right -> RunRight
                if (Math.Abs(stepDx) >= 1.2 && Math.Abs(stepDx) >= Math.Abs(stepDy) * 0.45)
                {
                    _facingDir = stepDx < 0 ? -1 : 1;
                    _runHoldTimer = 0.24;
                }
                else if (Math.Abs(_dragVelX) > 45.0 && Math.Abs(_dragVelX) >= Math.Abs(_dragVelY) * 0.6)
                {
                    _facingDir = _dragVelX < 0 ? -1 : 1;
                    _runHoldTimer = 0.22;
                }

                // Keep body upright and steady while running (no stacked tilt/wobble!)
                if (_runHoldTimer > 0)
                {
                    _dragAngleVel = 0;
                    _dragAngle *= 0.7;
                }
                else
                {
                    double swingTarget = Math.Max(-12.0, Math.Min(12.0, -stepDx * 0.55));
                    _dragAngleVel += (swingTarget - _dragAngle) * 0.16;
                }

                UpdateVisualAction(false);

                if (_config.EnableParticles && _sparkleCooldown <= 0)
                {
                    if (_runHoldTimer > 0)
                    {
                        SpawnRunDustSparkle(_facingDir);
                        _sparkleCooldown = 0.042;
                    }
                    else
                    {
                        SpawnDragSparkle();
                        _sparkleCooldown = 0.06;
                    }
                }
            }
        }

        private void OnPetMouseUp(object sender, MouseButtonEventArgs e)
        {
            if (!_isMouseDown) return;
            _isMouseDown = false;
            _petHost.ReleaseMouseCapture();

            if (_isDragging)
            {
                _isDragging = false;

                // If released mid-sprint, do a cute 0.26s momentum coast stride before landing!
                if (_runHoldTimer > 0 && Math.Abs(_dragVelX) > 90.0)
                {
                    _coastVelX = Math.Max(-360.0, Math.Min(360.0, _dragVelX * 0.42));
                    _coastTimer = 0.26;
                }
                else
                {
                    _squashX = 1.09;
                    _squashY = 0.91;
                    SpawnSparkleBurst(6);
                }

                Left = ClampToWorkAreaX(Left);
                Top = ClampToWorkAreaY(Top);
                SavePosition();
                _nextPatrolCountdown = 12.0 + _rng.NextDouble() * 10.0;
                UpdateVisualAction(false);
            }
            else
            {
                DateTime now = DateTime.UtcNow;
                if ((now - _lastClickUtc).TotalMilliseconds < 320)
                {
                    _lastClickUtc = DateTime.MinValue;
                    _chatWindow.HideSmooth();
                    PetForm target = _currentForm == PetForm.Chibi ? PetForm.Normal : PetForm.Chibi;
                    SwitchForm(target, true);
                }
                else
                {
                    _lastClickUtc = now;
                    _squashX = 1.08;
                    _squashY = 0.92;
                    ToggleChatWindow();
                }
            }
            e.Handled = true;
        }

        private void OnPetMouseWheel(object sender, MouseWheelEventArgs e)
        {
            double delta = e.Delta > 0 ? 0.08 : -0.08;
            double next = Math.Max(0.6, Math.Min(1.6, _config.Scale + delta));
            if (Math.Abs(next - _config.Scale) > 0.001)
            {
                double oldCenterX = Left + Width * 0.5;
                double oldBottomY = Top + Height;
                _config.Scale = Math.Round(next, 2);
                _config.Save();
                ApplyFormLayout(true);
                Left = ClampToWorkAreaX(oldCenterX - Width * 0.5);
                Top = ClampToWorkAreaY(oldBottomY - Height);
                SavePosition();
                ShowToast(PetI18n.Tf("Scale: {0}%", "缩放：{0}%", (int)Math.Round(_config.Scale * 100)), 1.0);
            }
        }

        private void ToggleChatWindow()
        {
            _isPatrolling = false;
            if (_chatWindow.IsVisible)
            {
                _chatWindow.HideSmooth();
            }
            else
            {
                CheckAntigravityStatusNow(false);
                double petLeft = Left + Canvas.GetLeft(_petHost);
                double petTop = Top + Canvas.GetTop(_petHost);
                _chatWindow.ShowNearPet(new Rect(petLeft, petTop, _petHost.Width, _petHost.Height));
            }
        }

        private void OnPetRightClick(object sender, MouseButtonEventArgs e)
        {
            ContextMenu menu = BuildContextMenu();
            menu.IsOpen = true;
            e.Handled = true;
        }

        private ContextMenu BuildContextMenu()
        {
            ContextMenu menu = new ContextMenu();

            menu.Items.Add(MakeMenuItem(PetI18n.T("💬 Quick Chat (Alt+G)", "💬 打开快捷对话 (Alt+G)"), false, delegate { ToggleChatWindow(); }));
            menu.Items.Add(new Separator());

            menu.Items.Add(MakeMenuItem(PetI18n.T("✦ Chibi Gemini", "✦ 小Gemini (Q版)"), _currentForm == PetForm.Chibi, delegate { SwitchForm(PetForm.Chibi, true); }));
            menu.Items.Add(MakeMenuItem(PetI18n.T("✦ Full Gemini", "✦ 大Gemini (正常版)"), _currentForm == PetForm.Normal, delegate { SwitchForm(PetForm.Normal, true); }));
            menu.Items.Add(MakeMenuItem(PetI18n.T("✦ Mini Star Orb", "✦ 迷你星标 (Mini)"), _currentForm == PetForm.Mini, delegate { SwitchForm(PetForm.Mini, true); }));
            menu.Items.Add(new Separator());

            MenuItem fpsMenu = new MenuItem { Header = PetI18n.T("⚡ Animation FPS", "⚡ 动画帧率") };
            fpsMenu.Items.Add(MakeMenuItem(PetI18n.T("Classic Dot Style (12 FPS)", "经典 Dot 风格 (12 FPS)"), _config.AnimationFps <= 14, delegate { SetAnimationFps(12); }));
            fpsMenu.Items.Add(MakeMenuItem(PetI18n.T("Smooth High-FPS (24 FPS · Recommended)", "高帧率流畅 (24 FPS · 推荐)"), _config.AnimationFps > 14 && _config.AnimationFps <= 28, delegate { SetAnimationFps(24); }));
            fpsMenu.Items.Add(MakeMenuItem(PetI18n.T("Ultra Smooth (36 FPS)", "极速丝滑 (36 FPS)"), _config.AnimationFps > 28, delegate { SetAnimationFps(36); }));
            menu.Items.Add(fpsMenu);

            MenuItem sizeMenu = new MenuItem { Header = PetI18n.T("📐 Scale", "📐 调整大小") };
            sizeMenu.Items.Add(MakeMenuItem(PetI18n.T("Small (80%)", "小号 (80%)"), Math.Abs(_config.Scale - 0.8) < 0.05, delegate { SetScalePreset(0.8); }));
            sizeMenu.Items.Add(MakeMenuItem(PetI18n.T("Standard (100%)", "标准 (100%)"), Math.Abs(_config.Scale - 1.0) < 0.05, delegate { SetScalePreset(1.0); }));
            sizeMenu.Items.Add(MakeMenuItem(PetI18n.T("Large (125%)", "大号 (125%)"), Math.Abs(_config.Scale - 1.25) < 0.05, delegate { SetScalePreset(1.25); }));
            menu.Items.Add(sizeMenu);

            string langSetting = PetI18n.NormalizeSetting(_config.Language);
            MenuItem langMenu = new MenuItem { Header = PetI18n.T("🌐 Language / 语言", "🌐 语言 / Language") };
            langMenu.Items.Add(MakeMenuItem(PetI18n.T("Auto (System)", "跟随系统 (Auto)"), langSetting == "auto", delegate { SetLanguage("auto"); }));
            langMenu.Items.Add(MakeMenuItem("English", langSetting == "en", delegate { SetLanguage("en"); }));
            langMenu.Items.Add(MakeMenuItem("简体中文", langSetting == "zh", delegate { SetLanguage("zh"); }));
            menu.Items.Add(langMenu);

            menu.Items.Add(MakeMenuItem(PetI18n.T("🪐 Antigravity Float Mode (Zero-G)", "🪐 反重力悬浮模式（不受重力）"), !_config.EnableGravity, delegate
            {
                ToggleGravityMode();
            }));

            menu.Items.Add(MakeMenuItem(PetI18n.T("🐾 Autonomous Strolling", "🐾 自主散步漫游"), _config.EnableAutoPatrol, delegate
            {
                _config.EnableAutoPatrol = !_config.EnableAutoPatrol;
                if (!_config.EnableAutoPatrol) _isPatrolling = false;
                _config.Save();
                UpdateVisualAction(false);
            }));

            menu.Items.Add(MakeMenuItem(PetI18n.T("📌 Always on Top", "📌 窗口置顶"), _config.AlwaysOnTop, delegate
            {
                _config.AlwaysOnTop = !_config.AlwaysOnTop;
                Topmost = _config.AlwaysOnTop;
                _config.Save();
            }));

            menu.Items.Add(MakeMenuItem(PetI18n.T("✨ Sparkle Particles", "✨ 星光粒子特效"), _config.EnableParticles, delegate
            {
                _config.EnableParticles = !_config.EnableParticles;
                _config.Save();
            }));

            menu.Items.Add(MakeMenuItem(PetI18n.T("🔄 Reconnect Antigravity", "🔄 重新检测反重力连接"), false, delegate { CheckAntigravityStatusNow(true); }));
            menu.Items.Add(MakeMenuItem(PetI18n.T("🚀 Launch Antigravity", "🚀 启动 Antigravity"), false, delegate { _client.TryLaunchAntigravity(); }));
            menu.Items.Add(MakeMenuItem(PetI18n.T("🎯 Reset Position", "🎯 重置桌宠位置"), false, delegate
            {
                _isPatrolling = false;
                Rect work = SystemParameters.WorkArea;
                Left = work.Right - Width - 18;
                Top = work.Bottom - Height - 14;
                SavePosition();
            }));
            menu.Items.Add(new Separator());
            menu.Items.Add(MakeMenuItem(PetI18n.T("Hide to Tray", "隐藏到托盘"), false, delegate { _chatWindow.HideSmooth(); Hide(); }));
            menu.Items.Add(MakeMenuItem(PetI18n.T("Exit Gemini Pet", "退出 Gemini 桌宠"), false, delegate { ExitApplication(); }));

            return menu;
        }

        private void SetLanguage(string languageSetting)
        {
            _config.Language = PetI18n.NormalizeSetting(languageSetting);
            _config.Save();
            PetI18n.SetLanguage(_config.Language);

            UpdateGravityUi();
            RebuildTrayMenu();
            if (_chatWindow != null)
            {
                _chatWindow.RefreshLanguage();
            }
            CheckAntigravityStatusNow(false);

            ShowToast(PetI18n.T("Language switched to English ✦", "界面已切换为简体中文 ✦"), 2.2);
        }

        private static MenuItem MakeMenuItem(string header, bool isChecked, Action onClick)
        {
            MenuItem item = new MenuItem { Header = header, IsChecked = isChecked };
            item.Click += delegate { onClick(); };
            return item;
        }

        private void SetAnimationFps(int fps)
        {
            _config.AnimationFps = fps;
            _config.Save();
            ShowToast(PetI18n.Tf("Animation FPS set to {0} FPS ✦", "动画帧率已切换为 {0} FPS ✦", fps), 2.0);
        }

        private void SetScalePreset(double scale)
        {
            double oldCenterX = Left + Width * 0.5;
            double oldBottomY = Top + Height;
            _config.Scale = scale;
            _config.Save();
            ApplyFormLayout(true);
            Left = ClampToWorkAreaX(oldCenterX - Width * 0.5);
            Top = ClampToWorkAreaY(oldBottomY - Height);
            SavePosition();
        }

        private void ShowToast(string text, double durationSeconds)
        {
            _toastText.Text = text;
            _toastExpireUtc = DateTime.UtcNow.AddSeconds(durationSeconds);
            UpdateToastLayout(true);
        }

        private void UpdateToastLayout(bool show)
        {
            if (!show)
            {
                _toastPill.Visibility = Visibility.Collapsed;
                return;
            }
            _toastPill.Visibility = Visibility.Visible;
            _toastPill.Measure(new Size(Width + 80, 40));
            double pillW = _toastPill.DesiredSize.Width;
            double left = Math.Max(4, (Width - pillW) * 0.5);
            Canvas.SetLeft(_toastPill, left);
            Canvas.SetTop(_toastPill, 6);
        }

        private void OnFrameUpdate(object sender, EventArgs e)
        {
            double now = _clock.Elapsed.TotalSeconds;
            double dt = now - _lastFrameSec;
            if (dt <= 0 || dt > 0.1) dt = 0.016;
            _lastFrameSec = now;

            if (_sparkleCooldown > 0) _sparkleCooldown -= dt;

            // Decay drag velocity and run-hold hysteresis smoothly when mouse pauses
            if (_isDragging)
            {
                _dragVelX *= Math.Pow(0.03, dt);
                _dragVelY *= Math.Pow(0.03, dt);
                if (_runHoldTimer > 0)
                {
                    _runHoldTimer -= dt;
                    if (_runHoldTimer <= 0)
                    {
                        _runHoldTimer = 0;
                        UpdateVisualAction(false);
                    }
                }
            }

            // Post-drag momentum coast stride
            if (!_isDragging && _coastTimer > 0)
            {
                _coastTimer -= dt;
                double nextLeft = ClampToWorkAreaX(Left + _coastVelX * dt);
                Left = nextLeft;
                _coastVelX *= Math.Pow(0.02, dt);

                if (_config.EnableParticles && _sparkleCooldown <= 0)
                {
                    SpawnRunDustSparkle(_facingDir);
                    _sparkleCooldown = 0.065;
                }

                if (_coastTimer <= 0)
                {
                    _coastTimer = 0;
                    _squashX = 1.09;
                    _squashY = 0.91;
                    SavePosition();
                    SpawnSparkleBurst(5);
                    UpdateVisualAction(false);
                }
            }

            // Dot-style Autonomous Patrol (she occasionally trots a bit on screen!)
            UpdateAutoPatrol(dt);

            // Real Gravity & Window-Top Landing Physics (when Gravity Mode is enabled!)
            UpdateGravityPhysics(dt);

            // Smoothly fade in/out the quick Gravity/Float hover toolbar
            UpdateHoverBarVisibility(dt);

            // Advance high-FPS multi-frame sprite animation!
            RenderCurrentAnimationFrame(dt);

            // 60fps secondary physics transforms (steady run posture, smooth damping)
            if (_isDragging)
            {
                if (_currentAction == PetActionState.RunLeft || _currentAction == PetActionState.RunRight)
                {
                    _dragAngle *= Math.Pow(0.005, dt);
                    _dragAngleVel = 0;
                    _rotateTransform.Angle = 0;
                    _scaleTransform.ScaleX = 1.0;
                    _scaleTransform.ScaleY = 1.0;
                    _translateTransform.Y = 0;
                }
                else
                {
                    _dragAngle += _dragAngleVel * dt * 8.0;
                    _dragAngle *= Math.Pow(0.05, dt);
                    _dragAngleVel *= Math.Pow(0.03, dt);
                    double wiggle = Math.Sin(now * 10.0) * 1.4;
                    _rotateTransform.Angle = Math.Max(-14.0, Math.Min(14.0, _dragAngle + wiggle));
                    _scaleTransform.ScaleX = 0.99;
                    _scaleTransform.ScaleY = 1.015;
                    _translateTransform.Y = -2.0;
                }
            }
            else if (_isFalling)
            {
                _rotateTransform.Angle = Math.Sin(now * 8.0) * 2.0;
                _scaleTransform.ScaleX = 0.98;
                _scaleTransform.ScaleY = 1.025;
                _translateTransform.Y = 0;
            }
            else if (_currentAction == PetActionState.RunLeft || _currentAction == PetActionState.RunRight)
            {
                _dragAngle *= Math.Pow(0.01, dt);
                _squashX += (1.0 - _squashX) * Math.Min(1.0, dt * 12.0);
                _squashY += (1.0 - _squashY) * Math.Min(1.0, dt * 12.0);
                _morphScale += (1.0 - _morphScale) * Math.Min(1.0, dt * 10.0);

                _scaleTransform.ScaleX = _squashX * _morphScale;
                _scaleTransform.ScaleY = _squashY * _morphScale;
                _rotateTransform.Angle = _dragAngle;
                _translateTransform.Y = 0;
            }
            else
            {
                _dragAngle *= Math.Pow(0.002, dt);
                _dragAngleVel = 0;

                // When standing solidly under Gravity, keep feet planted on the window/taskbar!
                // When in Antigravity Float mode (or Mini orb), float weightlessly in midair!
                bool shouldFloatBob = (!_config.EnableGravity) || _currentForm == PetForm.Mini;
                double floatSpeed = _currentAction == PetActionState.Sleep ? 1.4 : (_currentAction == PetActionState.Think ? 3.2 : 2.2);
                double floatAmp = shouldFloatBob ? (_currentForm == PetForm.Mini ? 5.5 : 5.0) : 0.0;
                double floatY = Math.Sin(now * floatSpeed) * floatAmp;
                double idleTilt = _currentForm == PetForm.Mini
                    ? Math.Sin(now * 1.6) * 10.0
                    : (shouldFloatBob ? Math.Sin(now * 1.35) * 1.6 : 0.0);

                _squashX += (1.0 - _squashX) * Math.Min(1.0, dt * 11.0);
                _squashY += (1.0 - _squashY) * Math.Min(1.0, dt * 11.0);
                _morphScale += (1.0 - _morphScale) * Math.Min(1.0, dt * 10.0);

                _scaleTransform.ScaleX = _squashX * _morphScale;
                _scaleTransform.ScaleY = _squashY * _morphScale;
                _rotateTransform.Angle = _dragAngle + idleTilt;
                _translateTransform.Y = floatY;

                if (_config.EnableParticles && (_currentAction == PetActionState.Think || !_config.EnableGravity || _currentForm == PetForm.Mini))
                {
                    _idleSparkleTimer -= dt;
                    if (_idleSparkleTimer <= 0)
                    {
                        SpawnAmbientSparkle();
                        _idleSparkleTimer = _currentAction == PetActionState.Think ? 0.35 : 0.95;
                    }
                }
            }

            // Update floating toast / activity pill
            if (DateTime.UtcNow < _toastExpireUtc)
            {
                UpdateToastLayout(true);
            }
            else if (!string.IsNullOrEmpty(_activityPillText))
            {
                if (_toastText.Text != _activityPillText) _toastText.Text = _activityPillText;
                UpdateToastLayout(true);
            }
            else if (_toastPill.Visibility == Visibility.Visible)
            {
                UpdateToastLayout(false);
            }

            UpdateParticles(dt);
        }

        private void UpdateHoverBarVisibility(double dt)
        {
            if (_hoverBar == null) return;
            bool wantVisible = _isPointerOverPet && !_isDragging && !_isFalling;
            double target = wantVisible ? 1.0 : 0.0;
            _hoverBarOpacity += (target - _hoverBarOpacity) * Math.Min(1.0, dt * 14.0);

            if (_hoverBarOpacity < 0.03)
            {
                if (_hoverBar.Visibility == Visibility.Visible)
                {
                    _hoverBar.Visibility = Visibility.Collapsed;
                }
            }
            else
            {
                if (_hoverBar.Visibility != Visibility.Visible)
                {
                    _hoverBar.Visibility = Visibility.Visible;
                }
                _hoverBar.Opacity = _hoverBarOpacity;
            }
        }

        private void UpdateGravityPhysics(double dt)
        {
            if (!_config.EnableGravity || _isDragging)
            {
                _isFalling = false;
                _velY = 0;
                return;
            }

            // If currently standing on a moving window, ride smoothly along with that window!
            if (_isGrounded && _standingHwnd != IntPtr.Zero)
            {
                Rect movedRect;
                if (_surfaceTracker.TryGetWindowBounds(_standingHwnd, this, out movedRect))
                {
                    if (!_standingWinRect.IsEmpty)
                    {
                        double dx = movedRect.Left - _standingWinRect.Left;
                        double dy = movedRect.Top - _standingWinRect.Top;
                        if (Math.Abs(dx) > 0.5 || Math.Abs(dy) > 0.5)
                        {
                            Left = ClampToWorkAreaX(Left + dx);
                            Top = Top + dy;
                        }
                    }
                    _standingWinRect = movedRect;
                }
                else
                {
                    _standingHwnd = IntPtr.Zero;
                    _standingWinRect = Rect.Empty;
                }
            }

            double footX = GetFootCenterX();
            double footY = GetFootScreenY();
            double footHalfW = Math.Max(22.0, _petHost.Width * 0.22);
            double snapTolerance = _isGrounded ? 16.0 : 8.0;

            DesktopSurface surface = _surfaceTracker.FindLandingSurface(footX, footHalfW, footY, snapTolerance, this);
            double targetFootY = surface.Bounds.Top;

            if (footY < targetFootY - 2.0)
            {
                // In the air -> accelerate smoothly downward under real gravity!
                _isGrounded = false;
                _standingHwnd = IntPtr.Zero;
                _standingWinRect = Rect.Empty;

                const double GravityAccel = 1850.0;
                const double MaxFallSpeed = 1450.0;
                _velY = Math.Min(MaxFallSpeed, _velY + GravityAccel * dt);
                double nextFootY = footY + _velY * dt;

                if (nextFootY >= targetFootY)
                {
                    // Touchdown! Snap cleanly onto the window top or taskbar with elastic bounce!
                    SetFootScreenY(targetFootY);
                    bool wasFastFall = _velY > 220.0;
                    _velY = 0;
                    _isFalling = false;
                    _isGrounded = true;
                    _standingHwnd = surface.Hwnd;
                    _standingWinRect = surface.Bounds;
                    if (wasFastFall)
                    {
                        _squashX = 1.13;
                        _squashY = 0.87;
                        SpawnSparkleBurst(7);
                    }
                    SavePosition();
                    UpdateVisualAction(false);
                }
                else
                {
                    SetFootScreenY(nextFootY);
                    if (_velY > 110.0 && !_isFalling)
                    {
                        _isFalling = true;
                        _isPatrolling = false;
                        UpdateVisualAction(false);
                    }
                }
            }
            else
            {
                // Grounded on window top or taskbar bottom
                if (Math.Abs(footY - targetFootY) > 0.5)
                {
                    SetFootScreenY(targetFootY);
                }
                if (_isFalling)
                {
                    _isFalling = false;
                    _squashX = 1.11;
                    _squashY = 0.89;
                    UpdateVisualAction(false);
                }
                _velY = 0;
                _isGrounded = true;
                _standingHwnd = surface.Hwnd;
                _standingWinRect = surface.Bounds;
            }
        }

        private void UpdateAutoPatrol(double dt)
        {
            if (!_config.EnableAutoPatrol || _currentForm == PetForm.Mini || _isDragging || _isFalling || _coastTimer > 0 || _chatWindow.IsVisible || _isChatThinking)
            {
                if (_isPatrolling)
                {
                    _isPatrolling = false;
                    UpdateVisualAction(false);
                }
                return;
            }

            // Only patrol when awake (idle), not while sleeping offline
            if (_currentAction == PetActionState.Sleep || _currentAction == PetActionState.Think)
            {
                _isPatrolling = false;
                return;
            }

            if (_isPatrolling)
            {
                double diff = _patrolTargetX - Left;
                double step = _patrolSpeed * dt;
                if (Math.Abs(diff) <= step + 2.0)
                {
                    Left = _patrolTargetX;
                    _isPatrolling = false;
                    _squashX = 1.07;
                    _squashY = 0.93;
                    _nextPatrolCountdown = 13.0 + _rng.NextDouble() * 12.0;
                    SavePosition();
                    UpdateVisualAction(false);
                }
                else
                {
                    int dir = diff < 0 ? -1 : 1;
                    _facingDir = dir;
                    Left = ClampToWorkAreaX(Left + dir * step);
                    UpdateVisualAction(false);

                    if (_config.EnableParticles && _sparkleCooldown <= 0)
                    {
                        SpawnRunDustSparkle(dir);
                        _sparkleCooldown = 0.12;
                    }
                }
            }
            else
            {
                _nextPatrolCountdown -= dt;
                if (_nextPatrolCountdown <= 0)
                {
                    Rect work = SystemParameters.WorkArea;
                    double minX = work.Left + 10;
                    double maxX = Math.Max(minX + 20, work.Right - Width - 10);

                    double offset = (90.0 + _rng.NextDouble() * 170.0) * (_rng.Next(2) == 0 ? -1.0 : 1.0);
                    double target = Left + offset;
                    if (target < minX) target = Left + Math.Abs(offset);
                    if (target > maxX) target = Left - Math.Abs(offset);
                    target = Math.Max(minX, Math.Min(maxX, target));

                    if (Math.Abs(target - Left) > 50.0)
                    {
                        _patrolTargetX = target;
                        _patrolSpeed = 105.0 + _rng.NextDouble() * 55.0;
                        _facingDir = target < Left ? -1 : 1;
                        _isPatrolling = true;
                        UpdateVisualAction(false);
                    }
                    else
                    {
                        _nextPatrolCountdown = 10.0;
                    }
                }
            }
        }

        private void SpawnRunDustSparkle(int facingDir)
        {
            // Spawn foot dust & speed sparkles trailing behind her boots!
            double footX = Canvas.GetLeft(_petHost) + _petHost.Width * (facingDir < 0 ? 0.66 : 0.34);
            double footY = Canvas.GetTop(_petHost) + _petHost.Height * (0.76 + _rng.NextDouble() * 0.14);
            double trailVx = -facingDir * (45.0 + _rng.NextDouble() * 55.0);
            double trailVy = -10.0 - _rng.NextDouble() * 22.0;
            AddSparkle(footX, footY, trailVx, trailVy, 0.42);
        }

        private void SpawnDragSparkle()
        {
            double cx = Canvas.GetLeft(_petHost) + _petHost.Width * (0.25 + _rng.NextDouble() * 0.5);
            double cy = Canvas.GetTop(_petHost) + _petHost.Height * (0.25 + _rng.NextDouble() * 0.55);
            AddSparkle(cx, cy, (_rng.NextDouble() - 0.5) * 35.0, 15.0 + _rng.NextDouble() * 25.0, 0.55);
        }

        private void SpawnAmbientSparkle()
        {
            double cx = Canvas.GetLeft(_petHost) + _petHost.Width * (0.15 + _rng.NextDouble() * 0.7);
            double cy = Canvas.GetTop(_petHost) + _petHost.Height * (0.15 + _rng.NextDouble() * 0.65);
            AddSparkle(cx, cy, (_rng.NextDouble() - 0.5) * 14.0, -18.0 - _rng.NextDouble() * 14.0, 0.9);
        }

        private void SpawnSparkleBurst(int count)
        {
            if (!_config.EnableParticles) return;
            double cx = Canvas.GetLeft(_petHost) + _petHost.Width * 0.5;
            double cy = Canvas.GetTop(_petHost) + _petHost.Height * 0.48;
            for (int i = 0; i < count; i++)
            {
                double angle = (Math.PI * 2.0 * i) / count + _rng.NextDouble() * 0.4;
                double speed = 42.0 + _rng.NextDouble() * 68.0;
                AddSparkle(cx, cy, Math.Cos(angle) * speed, Math.Sin(angle) * speed, 0.65);
            }
        }

        private void AddSparkle(double x, double y, double vx, double vy, double maxLife)
        {
            if (_particles.Count > 32) return;

            double size = 6.0 + _rng.NextDouble() * 6.0;
            Color[] palette = new Color[]
            {
                Color.FromRgb(186, 168, 255),
                Color.FromRgb(255, 186, 240),
                Color.FromRgb(255, 226, 146),
                Color.FromRgb(158, 212, 255)
            };
            Color col = palette[_rng.Next(palette.Length)];

            System.Windows.Shapes.Path star = new System.Windows.Shapes.Path
            {
                Data = Geometry.Parse("M 6,0 Q 7,5 12,6 Q 7,7 6,12 Q 5,7 0,6 Q 5,5 6,0 Z"),
                Fill = new SolidColorBrush(col),
                Width = size,
                Height = size,
                Stretch = Stretch.Fill,
                IsHitTestVisible = false
            };

            Canvas.SetLeft(star, x - size * 0.5);
            Canvas.SetTop(star, y - size * 0.5);
            _particleCanvas.Children.Add(star);

            _particles.Add(new SparkleParticle
            {
                Element = star,
                X = x,
                Y = y,
                Vx = vx,
                Vy = vy,
                Life = maxLife,
                MaxLife = maxLife,
                Size = size
            });
        }

        private void UpdateParticles(double dt)
        {
            for (int i = _particles.Count - 1; i >= 0; i--)
            {
                SparkleParticle p = _particles[i];
                p.Life -= dt;
                if (p.Life <= 0)
                {
                    _particleCanvas.Children.Remove(p.Element);
                    _particles.RemoveAt(i);
                    continue;
                }

                p.X += p.Vx * dt;
                p.Y += p.Vy * dt;
                p.Vx *= Math.Pow(0.25, dt);
                p.Vy *= Math.Pow(0.25, dt);
                p.Element.Opacity = Math.Max(0, Math.Min(1, p.Life / p.MaxLife));
                Canvas.SetLeft(p.Element, p.X - p.Size * 0.5);
                Canvas.SetTop(p.Element, p.Y - p.Size * 0.5);
            }
        }

        private void SetupTrayIcon()
        {
            _trayIcon = new WinForms.NotifyIcon();
            _trayIcon.Icon = LoadTrayIcon();
            _trayIcon.Visible = true;
            RebuildTrayMenu();

            _trayIcon.MouseClick += delegate(object s, WinForms.MouseEventArgs args)
            {
                if (args.Button == WinForms.MouseButtons.Left)
                {
                    Dispatcher.BeginInvoke(new Action(delegate
                    {
                        if (!IsVisible) Show();
                        Activate();
                        ToggleChatWindow();
                    }));
                }
            };
        }

        private void RebuildTrayMenu()
        {
            if (_trayIcon == null) return;
            _trayIcon.Text = PetI18n.T("Gemini Desktop Pet · Antigravity", "Gemini 娘桌宠 · Antigravity");

            WinForms.ContextMenuStrip oldMenu = _trayIcon.ContextMenuStrip;
            WinForms.ContextMenuStrip menu = new WinForms.ContextMenuStrip();
            menu.Items.Add(PetI18n.T("Show / Bring to Front", "显示/置前 Gemini 娘"), null, delegate { Show(); Activate(); });
            menu.Items.Add(PetI18n.T("Quick Chat (Alt+G)", "打开快捷对话 (Alt+G)"), null, delegate { Show(); Activate(); ToggleChatWindow(); });
            menu.Items.Add(new WinForms.ToolStripSeparator());
            menu.Items.Add(PetI18n.T("Switch to Chibi Gemini", "切换到 小Gemini (Q版)"), null, delegate { Show(); SwitchForm(PetForm.Chibi, true); });
            menu.Items.Add(PetI18n.T("Switch to Full Gemini", "切换到 大Gemini (正常版)"), null, delegate { Show(); SwitchForm(PetForm.Normal, true); });
            menu.Items.Add(PetI18n.T("Switch to Mini Star Orb", "切换到 迷你星标 (Mini)"), null, delegate { Show(); SwitchForm(PetForm.Mini, true); });
            menu.Items.Add(new WinForms.ToolStripSeparator());
            menu.Items.Add(PetI18n.T("Toggle Gravity / Float", "切换 重力 / 反重力悬浮"), null, delegate { Show(); ToggleGravityMode(); });

            WinForms.ToolStripMenuItem langMenu = new WinForms.ToolStripMenuItem(PetI18n.T("Language / 语言", "语言 / Language"));
            langMenu.DropDownItems.Add(PetI18n.T("Auto (System)", "跟随系统 (Auto)"), null, delegate { Dispatcher.BeginInvoke(new Action(delegate { SetLanguage("auto"); })); });
            langMenu.DropDownItems.Add("English", null, delegate { Dispatcher.BeginInvoke(new Action(delegate { SetLanguage("en"); })); });
            langMenu.DropDownItems.Add("简体中文", null, delegate { Dispatcher.BeginInvoke(new Action(delegate { SetLanguage("zh"); })); });
            menu.Items.Add(langMenu);

            menu.Items.Add(PetI18n.T("Reconnect Antigravity", "重新检测反重力连接"), null, delegate { CheckAntigravityStatusNow(true); });
            menu.Items.Add(PetI18n.T("Exit", "退出"), null, delegate { ExitApplication(); });

            _trayIcon.ContextMenuStrip = menu;
            if (oldMenu != null)
            {
                try { oldMenu.Dispose(); } catch { }
            }
        }

        private System.Drawing.Icon LoadTrayIcon()
        {
            try
            {
                string baseDir = AppDomain.CurrentDomain.BaseDirectory;
                string[] candidates = new string[]
                {
                    System.IO.Path.Combine(baseDir, "logo.png"),
                    System.IO.Path.Combine(baseDir, "..", "..", "assets", "logo.png"),
                    System.IO.Path.Combine(baseDir, "sprites", "chibi_idle.png")
                };
                foreach (string path in candidates)
                {
                    if (File.Exists(path))
                    {
                        using (System.Drawing.Bitmap raw = new System.Drawing.Bitmap(path))
                        using (System.Drawing.Bitmap bmp = new System.Drawing.Bitmap(raw, new System.Drawing.Size(32, 32)))
                        {
                            IntPtr hIcon = bmp.GetHicon();
                            return System.Drawing.Icon.FromHandle(hIcon);
                        }
                    }
                }
            }
            catch { }
            return System.Drawing.SystemIcons.Application;
        }

        public void ExitApplication()
        {
            _isClosing = true;
            Close();
            Application.Current.Shutdown();
        }

        private void OnWindowClosing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            if (!_isClosing)
            {
                e.Cancel = true;
                _chatWindow.HideSmooth();
                Hide();
                return;
            }

            CompositionTarget.Rendering -= OnFrameUpdate;
            if (_healthTimer != null) _healthTimer.Stop();

            try
            {
                if (_hwndSource != null)
                {
                    UnregisterHotKey(_hwndSource.Handle, HOTKEY_ID);
                    _hwndSource.RemoveHook(WndProc);
                }
            }
            catch { }

            if (_trayIcon != null)
            {
                _trayIcon.Visible = false;
                _trayIcon.Dispose();
                _trayIcon = null;
            }

            if (_chatWindow != null)
            {
                _chatWindow.Close();
            }
        }
    }
}
