using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;

namespace GeminiDesktopPet
{
    /// <summary>
    /// Sleek cosmic glassmorphic short dialog box inspired by ChatGPT Dot/Pet quick chat.
    /// Shows live Antigravity connection status, offline prompt with launch button,
    /// form switcher pills (Chibi / Normal / Mini), model selector, and compact chat history.
    /// </summary>
    public class ChatBubbleWindow : Window
    {
        private readonly AntigravityClient _client;
        private readonly PetConfig _config;

        private Border _rootCard;
        private Ellipse _statusDot;
        private TextBlock _statusLabel;
        private Button _btnChibi;
        private Button _btnNormal;
        private Button _btnMini;
        private Button _btnGravity;
        private Button _btnLang;
        private Button _btnNewChat;
        private Button _btnClose;

        private Border _offlineBanner;
        private TextBlock _offlineText;
        private Button _btnLaunch;
        private Button _btnRetry;

        private ScrollViewer _chatScroll;
        private StackPanel _chatStack;
        private Border _thinkingRow;
        private TextBlock _thinkingLabel;

        private TextBox _inputBox;
        private TextBlock _placeholderText;
        private Button _modelButton;
        private Button _sendButton;

        private bool _isSending;
        private AntigravityStatus _lastStatus;

        public event Action<PetForm> FormSwitchRequested;
        public event Action GravityToggleRequested;
        public event Action LanguageToggleRequested;
        public event Action<bool> ThinkingStateChanged;
        public event Action ReconnectRequested;

        public ChatBubbleWindow(AntigravityClient client, PetConfig config)
        {
            _client = client;
            _config = config;

            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            Topmost = true;
            Width = 376;
            SizeToContent = SizeToContent.Height;
            MaxHeight = 460;

            BuildUi();

            KeyDown += OnWindowKeyDown;
            Deactivated += OnWindowDeactivated;
        }

        private void BuildUi()
        {
            // Outer container for drop shadow margin
            Grid outer = new Grid();
            outer.Margin = new Thickness(12);

            _rootCard = new Border();
            _rootCard.CornerRadius = new CornerRadius(18);
            _rootCard.Background = new SolidColorBrush(Color.FromArgb(242, 16, 17, 34));
            _rootCard.BorderBrush = new LinearGradientBrush(
                Color.FromArgb(200, 148, 128, 255),
                Color.FromArgb(160, 235, 162, 255),
                45.0);
            _rootCard.BorderThickness = new Thickness(1.2);
            _rootCard.Effect = new DropShadowEffect
            {
                Color = Color.FromRgb(18, 12, 42),
                BlurRadius = 18,
                ShadowDepth = 4,
                Opacity = 0.65
            };

            StackPanel mainStack = new StackPanel();
            mainStack.Margin = new Thickness(12, 10, 12, 12);

            // 1. Header Bar
            Grid header = new Grid();
            header.Margin = new Thickness(0, 0, 0, 8);
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            StackPanel statusPanel = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            _statusDot = new Ellipse
            {
                Width = 8,
                Height = 8,
                Fill = new SolidColorBrush(Color.FromRgb(255, 193, 7)),
                Margin = new Thickness(0, 0, 6, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            _statusLabel = new TextBlock
            {
                Text = PetI18n.T("Gemini-chan · Checking...", "Gemini 娘 · 检测中..."),
                Foreground = new SolidColorBrush(Color.FromRgb(234, 232, 255)),
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                FontFamily = new FontFamily("Segoe UI, Microsoft YaHei UI"),
                VerticalAlignment = VerticalAlignment.Center
            };
            statusPanel.Children.Add(_statusDot);
            statusPanel.Children.Add(_statusLabel);
            Grid.SetColumn(statusPanel, 0);
            header.Children.Add(statusPanel);

            // Right side controls: Form pills + Gravity + Lang + New Chat + Close
            StackPanel rightControls = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };

            _btnChibi = CreatePillButton(PetI18n.T("S", "小"), PetI18n.T("Switch to Chibi Gemini", "切换到小Gemini (Q版)"), delegate { RequestForm(PetForm.Chibi); });
            _btnNormal = CreatePillButton(PetI18n.T("L", "大"), PetI18n.T("Switch to Full Gemini", "切换到大Gemini (正常版)"), delegate { RequestForm(PetForm.Normal); });
            _btnMini = CreatePillButton("✦", PetI18n.T("Switch to Mini Star Orb", "切换到迷你星标 (Mini)"), delegate { RequestForm(PetForm.Mini); });

            _btnGravity = new Button
            {
                Content = PetI18n.T("⬇ Gravity", "⬇ 重力"),
                ToolTip = PetI18n.T(
                    "Click to toggle: Gravity (stand on windows/taskbar) ↔ Antigravity Float",
                    "点击切换：重力落脚（站在桌面/窗口上方）↔ 反重力悬浮（不受重力）"),
                Height = 20,
                Padding = new Thickness(6, 0, 6, 0),
                Margin = new Thickness(5, 0, 0, 0),
                FontSize = 10.5,
                FontFamily = new FontFamily("Segoe UI, Microsoft YaHei UI"),
                Foreground = Brushes.White,
                Background = new SolidColorBrush(Color.FromRgb(64, 120, 214)),
                BorderThickness = new Thickness(0),
                Cursor = Cursors.Hand
            };
            _btnGravity.Template = CreateRoundedButtonTemplate(6);
            _btnGravity.Click += delegate
            {
                if (GravityToggleRequested != null) GravityToggleRequested();
            };

            _btnLang = new Button
            {
                Content = PetI18n.IsZh ? "EN" : "中",
                ToolTip = PetI18n.T("Switch UI language to Chinese (简体中文)", "切换界面语言为英文 (English)"),
                Height = 20,
                Padding = new Thickness(5, 0, 5, 0),
                Margin = new Thickness(4, 0, 0, 0),
                FontSize = 10,
                FontFamily = new FontFamily("Segoe UI, Microsoft YaHei UI"),
                Foreground = new SolidColorBrush(Color.FromRgb(210, 204, 255)),
                Background = new SolidColorBrush(Color.FromArgb(65, 134, 116, 240)),
                BorderThickness = new Thickness(0),
                Cursor = Cursors.Hand
            };
            _btnLang.Template = CreateRoundedButtonTemplate(6);
            _btnLang.Click += delegate
            {
                if (LanguageToggleRequested != null) LanguageToggleRequested();
            };

            _btnNewChat = CreateIconButton("+", PetI18n.T("Start new chat", "开启新对话"), delegate { StartNewChat(); });
            _btnNewChat.Margin = new Thickness(4, 0, 2, 0);
            _btnClose = CreateIconButton("×", PetI18n.T("Hide chat (Esc)", "收起对话框 (Esc)"), delegate { HideSmooth(); });

            rightControls.Children.Add(_btnChibi);
            rightControls.Children.Add(_btnNormal);
            rightControls.Children.Add(_btnMini);
            rightControls.Children.Add(_btnGravity);
            rightControls.Children.Add(_btnLang);
            rightControls.Children.Add(_btnNewChat);
            rightControls.Children.Add(_btnClose);
            Grid.SetColumn(rightControls, 1);
            header.Children.Add(rightControls);

            mainStack.Children.Add(header);

            // 2. Offline Warning Banner (visible only when Antigravity is NOT running)
            _offlineBanner = new Border();
            _offlineBanner.CornerRadius = new CornerRadius(11);
            _offlineBanner.Background = new SolidColorBrush(Color.FromArgb(46, 255, 184, 77));
            _offlineBanner.BorderBrush = new SolidColorBrush(Color.FromArgb(120, 255, 184, 77));
            _offlineBanner.BorderThickness = new Thickness(1);
            _offlineBanner.Padding = new Thickness(10, 8, 10, 8);
            _offlineBanner.Margin = new Thickness(0, 0, 0, 8);
            _offlineBanner.Visibility = Visibility.Collapsed;

            StackPanel offlineStack = new StackPanel();
            _offlineText = new TextBlock
            {
                Text = PetI18n.T(
                    "Antigravity is not running. Launch Antigravity to start chatting.",
                    "反重力 (Antigravity) 当前未运行，请先启动反重力后即可对话。"),
                Foreground = new SolidColorBrush(Color.FromRgb(255, 224, 166)),
                FontSize = 11.5,
                TextWrapping = TextWrapping.Wrap,
                FontFamily = new FontFamily("Segoe UI, Microsoft YaHei UI"),
                Margin = new Thickness(0, 0, 0, 6)
            };
            offlineStack.Children.Add(_offlineText);

            StackPanel offlineBtns = new StackPanel { Orientation = Orientation.Horizontal };
            _btnLaunch = CreateActionButton(PetI18n.T("Launch Antigravity", "启动 Antigravity"), Color.FromRgb(118, 94, 240), delegate
            {
                bool ok = _client.TryLaunchAntigravity();
                if (ok)
                {
                    _offlineText.Text = PetI18n.T(
                        "Launching Antigravity — Gemini-chan will connect automatically once ready ✨",
                        "正在启动 Antigravity，启动完成后桌宠会自动连线 ✨");
                }
                else
                {
                    _offlineText.Text = PetI18n.T(
                        "Default install path not found. Please launch Antigravity manually.",
                        "未找到默认安装路径，请手动打开 Antigravity 应用。");
                }
            });
            _btnRetry = CreateActionButton(PetI18n.T("Reconnect", "重新检测"), Color.FromRgb(56, 58, 92), delegate
            {
                if (ReconnectRequested != null) ReconnectRequested();
            });
            _btnRetry.Margin = new Thickness(6, 0, 0, 0);
            offlineBtns.Children.Add(_btnLaunch);
            offlineBtns.Children.Add(_btnRetry);
            offlineStack.Children.Add(offlineBtns);
            _offlineBanner.Child = offlineStack;
            mainStack.Children.Add(_offlineBanner);

            // 3. Compact Scrollable Chat Area
            _chatScroll = new ScrollViewer();
            _chatScroll.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            _chatScroll.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
            _chatScroll.MaxHeight = 210;
            _chatScroll.Margin = new Thickness(0, 0, 0, 8);
            _chatScroll.Visibility = Visibility.Collapsed;

            _chatStack = new StackPanel();
            _chatScroll.Content = _chatStack;
            mainStack.Children.Add(_chatScroll);

            // Thinking indicator row
            _thinkingRow = new Border();
            _thinkingRow.CornerRadius = new CornerRadius(10);
            _thinkingRow.Background = new SolidColorBrush(Color.FromArgb(40, 148, 128, 255));
            _thinkingRow.Padding = new Thickness(10, 6, 10, 6);
            _thinkingRow.Margin = new Thickness(0, 0, 0, 8);
            _thinkingRow.Visibility = Visibility.Collapsed;
            _thinkingLabel = new TextBlock
            {
                Text = PetI18n.T("✦ Gemini-chan is thinking...", "✦ Gemini 娘正在思考中..."),
                Foreground = new SolidColorBrush(Color.FromRgb(206, 194, 255)),
                FontSize = 11.5,
                FontFamily = new FontFamily("Segoe UI, Microsoft YaHei UI")
            };
            _thinkingRow.Child = _thinkingLabel;
            mainStack.Children.Add(_thinkingRow);

            // 4. Short Input Box + Controls
            Border inputBorder = new Border();
            inputBorder.CornerRadius = new CornerRadius(12);
            inputBorder.Background = new SolidColorBrush(Color.FromArgb(220, 26, 28, 52));
            inputBorder.BorderBrush = new SolidColorBrush(Color.FromArgb(130, 128, 114, 224));
            inputBorder.BorderThickness = new Thickness(1);
            inputBorder.Padding = new Thickness(8, 6, 6, 6);

            StackPanel inputStack = new StackPanel();

            Grid textGrid = new Grid();
            _placeholderText = new TextBlock
            {
                Text = PetI18n.T("Ask Antigravity anything... (Enter to send)", "和反重力说点什么... (Enter 发送)"),
                Foreground = new SolidColorBrush(Color.FromArgb(130, 194, 190, 232)),
                FontSize = 12.5,
                FontFamily = new FontFamily("Segoe UI, Microsoft YaHei UI"),
                IsHitTestVisible = false,
                Margin = new Thickness(4, 2, 4, 2)
            };
            _inputBox = new TextBox
            {
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Foreground = new SolidColorBrush(Color.FromRgb(245, 244, 255)),
                CaretBrush = new SolidColorBrush(Color.FromRgb(196, 165, 255)),
                FontSize = 12.5,
                FontFamily = new FontFamily("Segoe UI, Microsoft YaHei UI"),
                AcceptsReturn = true,
                TextWrapping = TextWrapping.Wrap,
                MaxHeight = 76,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                Padding = new Thickness(2)
            };
            _inputBox.TextChanged += delegate
            {
                _placeholderText.Visibility = string.IsNullOrEmpty(_inputBox.Text) ? Visibility.Visible : Visibility.Collapsed;
            };
            _inputBox.PreviewKeyDown += OnInputPreviewKeyDown;

            textGrid.Children.Add(_placeholderText);
            textGrid.Children.Add(_inputBox);
            inputStack.Children.Add(textGrid);

            // Bottom action row inside input box: model switcher + send button
            Grid bottomRow = new Grid();
            bottomRow.Margin = new Thickness(0, 6, 0, 0);
            bottomRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            bottomRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            _modelButton = new Button
            {
                Content = FormatModelLabel(_config.Model),
                Background = new SolidColorBrush(Color.FromArgb(55, 134, 116, 240)),
                Foreground = new SolidColorBrush(Color.FromRgb(206, 198, 255)),
                BorderThickness = new Thickness(0),
                FontSize = 11,
                FontFamily = new FontFamily("Segoe UI, Microsoft YaHei UI"),
                Padding = new Thickness(8, 3, 8, 3),
                HorizontalAlignment = HorizontalAlignment.Left,
                Cursor = Cursors.Hand,
                ToolTip = PetI18n.T("Click to switch model (Flash / Pro / Flash Lite)", "点击切换模型 (Flash / Pro / Flash Lite)")
            };
            _modelButton.Template = CreateRoundedButtonTemplate(8);
            _modelButton.Click += delegate { CycleModel(); };
            Grid.SetColumn(_modelButton, 0);
            bottomRow.Children.Add(_modelButton);

            _sendButton = new Button
            {
                Content = PetI18n.T("Send ✦", "发送 ✦"),
                Background = new LinearGradientBrush(
                    Color.FromRgb(124, 98, 250),
                    Color.FromRgb(186, 118, 255),
                    0.0),
                Foreground = Brushes.White,
                BorderThickness = new Thickness(0),
                FontSize = 11.5,
                FontWeight = FontWeights.SemiBold,
                FontFamily = new FontFamily("Microsoft YaHei UI, Segoe UI"),
                Padding = new Thickness(12, 4, 12, 4),
                Cursor = Cursors.Hand
            };
            _sendButton.Template = CreateRoundedButtonTemplate(9);
            _sendButton.Click += delegate { SendCurrentInput(); };
            Grid.SetColumn(_sendButton, 1);
            bottomRow.Children.Add(_sendButton);

            inputStack.Children.Add(bottomRow);
            inputBorder.Child = inputStack;
            mainStack.Children.Add(inputBorder);

            _rootCard.Child = mainStack;
            outer.Children.Add(_rootCard);
            Content = outer;

            UpdateFormHighlights(_config.GetPetForm());
            UpdateGravityButton(_config.EnableGravity);
        }

        private Button CreatePillButton(string text, string tooltip, Action onClick)
        {
            Button btn = new Button
            {
                Content = text,
                ToolTip = tooltip,
                Width = 22,
                Height = 20,
                Margin = new Thickness(2, 0, 0, 0),
                FontSize = 10.5,
                FontFamily = new FontFamily("Microsoft YaHei UI, Segoe UI"),
                Foreground = new SolidColorBrush(Color.FromRgb(205, 200, 240)),
                Background = new SolidColorBrush(Color.FromArgb(45, 255, 255, 255)),
                BorderThickness = new Thickness(0),
                Cursor = Cursors.Hand
            };
            btn.Template = CreateRoundedButtonTemplate(6);
            btn.Click += delegate { onClick(); };
            return btn;
        }

        private Button CreateIconButton(string text, string tooltip, Action onClick)
        {
            Button btn = new Button
            {
                Content = text,
                ToolTip = tooltip,
                Width = 22,
                Height = 20,
                Margin = new Thickness(2, 0, 0, 0),
                FontSize = 13,
                FontWeight = FontWeights.Bold,
                Foreground = new SolidColorBrush(Color.FromRgb(190, 186, 224)),
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Cursor = Cursors.Hand
            };
            btn.Template = CreateRoundedButtonTemplate(6);
            btn.Click += delegate { onClick(); };
            return btn;
        }

        private Button CreateActionButton(string text, Color bgColor, Action onClick)
        {
            Button btn = new Button
            {
                Content = text,
                Background = new SolidColorBrush(bgColor),
                Foreground = Brushes.White,
                BorderThickness = new Thickness(0),
                FontSize = 11,
                FontFamily = new FontFamily("Microsoft YaHei UI, Segoe UI"),
                Padding = new Thickness(10, 4, 10, 4),
                Cursor = Cursors.Hand
            };
            btn.Template = CreateRoundedButtonTemplate(7);
            btn.Click += delegate { onClick(); };
            return btn;
        }

        private static ControlTemplate CreateRoundedButtonTemplate(double radius)
        {
            ControlTemplate tpl = new ControlTemplate(typeof(Button));
            FrameworkElementFactory border = new FrameworkElementFactory(typeof(Border));
            border.SetValue(Border.CornerRadiusProperty, new CornerRadius(radius));
            border.SetBinding(Border.BackgroundProperty, new System.Windows.Data.Binding("Background") { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
            border.SetBinding(Border.PaddingProperty, new System.Windows.Data.Binding("Padding") { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });

            FrameworkElementFactory cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            cp.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            border.AppendChild(cp);

            tpl.VisualTree = border;
            return tpl;
        }

        public void UpdateFormHighlights(PetForm form)
        {
            Brush activeBg = new SolidColorBrush(Color.FromRgb(124, 98, 250));
            Brush inactiveBg = new SolidColorBrush(Color.FromArgb(40, 255, 255, 255));
            Brush activeFg = Brushes.White;
            Brush inactiveFg = new SolidColorBrush(Color.FromRgb(195, 190, 232));

            _btnChibi.Background = form == PetForm.Chibi ? activeBg : inactiveBg;
            _btnChibi.Foreground = form == PetForm.Chibi ? activeFg : inactiveFg;

            _btnNormal.Background = form == PetForm.Normal ? activeBg : inactiveBg;
            _btnNormal.Foreground = form == PetForm.Normal ? activeFg : inactiveFg;

            _btnMini.Background = form == PetForm.Mini ? activeBg : inactiveBg;
            _btnMini.Foreground = form == PetForm.Mini ? activeFg : inactiveFg;
        }

        public void UpdateGravityButton(bool enableGravity)
        {
            if (_btnGravity == null) return;
            if (enableGravity)
            {
                _btnGravity.Content = PetI18n.T("⬇ Gravity", "⬇ 重力");
                _btnGravity.Background = new SolidColorBrush(Color.FromRgb(58, 118, 212));
                _btnGravity.ToolTip = PetI18n.T(
                    "Gravity Mode (stands on windows/taskbar) — Click for Antigravity Float",
                    "当前：重力模式（可站在桌面底端或窗口上方）— 点击切换为反重力悬浮");
            }
            else
            {
                _btnGravity.Content = PetI18n.T("🪐 Float", "🪐 悬浮");
                _btnGravity.Background = new SolidColorBrush(Color.FromRgb(142, 92, 246));
                _btnGravity.ToolTip = PetI18n.T(
                    "Antigravity Float Mode (zero-G) — Click to restore Gravity",
                    "当前：反重力悬浮模式（不受重力自由漂浮）— 点击恢复重力");
            }
        }

        public void RefreshLanguage()
        {
            if (_btnChibi != null)
            {
                _btnChibi.Content = PetI18n.T("S", "小");
                _btnChibi.ToolTip = PetI18n.T("Switch to Chibi Gemini", "切换到小Gemini (Q版)");
            }
            if (_btnNormal != null)
            {
                _btnNormal.Content = PetI18n.T("L", "大");
                _btnNormal.ToolTip = PetI18n.T("Switch to Full Gemini", "切换到大Gemini (正常版)");
            }
            if (_btnMini != null)
            {
                _btnMini.ToolTip = PetI18n.T("Switch to Mini Star Orb", "切换到迷你星标 (Mini)");
            }
            if (_btnLang != null)
            {
                _btnLang.Content = PetI18n.IsZh ? "EN" : "中";
                _btnLang.ToolTip = PetI18n.T("Switch UI language to Chinese (简体中文)", "切换界面语言为英文 (English)");
            }
            if (_btnNewChat != null) _btnNewChat.ToolTip = PetI18n.T("Start new chat", "开启新对话");
            if (_btnClose != null) _btnClose.ToolTip = PetI18n.T("Hide chat (Esc)", "收起对话框 (Esc)");
            if (_btnLaunch != null) _btnLaunch.Content = PetI18n.T("Launch Antigravity", "启动 Antigravity");
            if (_btnRetry != null) _btnRetry.Content = PetI18n.T("Reconnect", "重新检测");
            if (_modelButton != null) _modelButton.ToolTip = PetI18n.T("Click to switch model (Flash / Pro / Flash Lite)", "点击切换模型 (Flash / Pro / Flash Lite)");
            if (_sendButton != null) _sendButton.Content = PetI18n.T("Send ✦", "发送 ✦");
            if (_thinkingLabel != null && !_isSending) _thinkingLabel.Text = PetI18n.T("✦ Gemini-chan is thinking...", "✦ Gemini 娘正在思考中...");
            UpdateGravityButton(_config.EnableGravity);
            if (_lastStatus != null)
            {
                UpdateAntigravityStatus(_lastStatus);
            }
            else if (_statusLabel != null)
            {
                _statusLabel.Text = PetI18n.T("Gemini-chan · Checking...", "Gemini 娘 · 检测中...");
                if (_placeholderText != null) _placeholderText.Text = PetI18n.T("Ask Antigravity anything... (Enter to send)", "和反重力说点什么... (Enter 发送)");
            }
        }

        public void UpdateAntigravityStatus(AntigravityStatus status)
        {
            _lastStatus = status;
            if (status == null) return;

            bool online = status.State == AntigravityConnectionState.OnlineIdle ||
                          status.State == AntigravityConnectionState.OnlineBusy;

            if (online)
            {
                _statusDot.Fill = status.State == AntigravityConnectionState.OnlineBusy
                    ? new SolidColorBrush(Color.FromRgb(186, 134, 255))
                    : new SolidColorBrush(Color.FromRgb(74, 222, 128));
                _statusLabel.Text = status.State == AntigravityConnectionState.OnlineBusy
                    ? PetI18n.T("Gemini-chan · ", "Gemini 娘 · ") + status.StatusText
                    : PetI18n.T("Gemini-chan · Online", "Gemini 娘 · 反重力在线");
                _offlineBanner.Visibility = Visibility.Collapsed;
                _placeholderText.Text = PetI18n.T("Ask Antigravity anything... (Enter to send)", "和反重力说点什么... (Enter 发送)");
            }
            else
            {
                _statusDot.Fill = new SolidColorBrush(Color.FromRgb(251, 191, 36));
                _statusLabel.Text = PetI18n.T("Gemini-chan · ", "Gemini 娘 · ") + status.StatusText;
                _offlineText.Text = status.DetailText;
                _offlineBanner.Visibility = Visibility.Visible;
                _placeholderText.Text = PetI18n.T("Antigravity is offline. Launch to chat...", "反重力未运行，启动后即可对话...");
            }
        }

        public void ShowNearPet(Rect petBounds)
        {
            UpdateLayout();
            double workLeft = SystemParameters.WorkArea.Left;
            double workTop = SystemParameters.WorkArea.Top;
            double workRight = SystemParameters.WorkArea.Right;
            double workBottom = SystemParameters.WorkArea.Bottom;

            double desiredH = ActualHeight > 40 ? ActualHeight : 180;
            double left;
            double top;

            // Prefer opening to the left of the pet if pet is on the right side of screen, otherwise right
            if (petBounds.Left - Width - 6 >= workLeft)
            {
                left = petBounds.Left - Width - 4;
            }
            else if (petBounds.Right + Width + 6 <= workRight)
            {
                left = petBounds.Right + 4;
            }
            else
            {
                left = Math.Max(workLeft + 8, Math.Min(workRight - Width - 8, petBounds.Left + (petBounds.Width - Width) / 2));
            }

            top = petBounds.Top + (petBounds.Height - desiredH) * 0.35;
            if (top + desiredH > workBottom - 8) top = workBottom - desiredH - 8;
            if (top < workTop + 8) top = workTop + 8;

            Left = left;
            Top = top;

            if (!IsVisible)
            {
                Opacity = 0;
                Show();
                DoubleAnimation fadeIn = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(160));
                BeginAnimation(OpacityProperty, fadeIn);
            }
            Activate();
            _inputBox.Focus();
        }

        public void HideSmooth()
        {
            if (!IsVisible) return;
            Hide();
        }

        private void RequestForm(PetForm form)
        {
            UpdateFormHighlights(form);
            if (FormSwitchRequested != null) FormSwitchRequested(form);
        }

        private void StartNewChat()
        {
            _client.ResetConversation();
            _chatStack.Children.Clear();
            _chatScroll.Visibility = Visibility.Collapsed;
            _inputBox.Focus();
        }

        private void CycleModel()
        {
            if (_config.Model == "flash") _config.Model = "pro";
            else if (_config.Model == "pro") _config.Model = "flash_lite";
            else _config.Model = "flash";

            _config.Save();
            _modelButton.Content = FormatModelLabel(_config.Model);
        }

        private static string FormatModelLabel(string model)
        {
            if (model == "pro") return "✦ Pro / Neon";
            if (model == "flash_lite") return "✦ Lite";
            return "✦ Flash";
        }

        private void OnInputPreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter && (Keyboard.Modifiers & ModifierKeys.Shift) == 0)
            {
                e.Handled = true;
                SendCurrentInput();
            }
            else if (e.Key == Key.Escape)
            {
                e.Handled = true;
                HideSmooth();
            }
        }

        private void OnWindowKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape)
            {
                HideSmooth();
            }
        }

        private void OnWindowDeactivated(object sender, EventArgs e)
        {
            // Keep open while waiting for a reply so the user doesn't lose progress
            if (!_isSending)
            {
                HideSmooth();
            }
        }

        private async void SendCurrentInput()
        {
            if (_isSending) return;
            string text = _inputBox.Text != null ? _inputBox.Text.Trim() : "";
            if (string.IsNullOrEmpty(text)) return;

            // If offline, show explicit reminder right away
            if (_lastStatus != null &&
                _lastStatus.State != AntigravityConnectionState.OnlineIdle &&
                _lastStatus.State != AntigravityConnectionState.OnlineBusy)
            {
                _offlineBanner.Visibility = Visibility.Visible;
                AppendMessage(false, PetI18n.T(
                    "Antigravity is offline right now — please launch Antigravity and enable the \"Gemini Desktop Pet\" plugin first ✨",
                    "反重力当前未运行哦～请先启动 Antigravity 并启用「Gemini Desktop Pet」插件，再和我对话吧 ✨"), true);
                return;
            }

            _inputBox.Text = "";
            AppendMessage(true, text, false);

            _isSending = true;
            _sendButton.IsEnabled = false;
            _thinkingLabel.Text = PetI18n.T("✦ Sending to Antigravity...", "✦ 正在发送给反重力...");
            _thinkingRow.Visibility = Visibility.Visible;
            if (ThinkingStateChanged != null) ThinkingStateChanged(true);

            try
            {
                ChatResult result = await _client.SendPromptAsync(text, _config.Model, delegate(string progress)
                {
                    Dispatcher.BeginInvoke(new Action(delegate
                    {
                        _thinkingLabel.Text = "✦ " + progress;
                    }));
                });

                if (result.Success)
                {
                    AppendMessage(false, result.Reply, false);
                }
                else
                {
                    if (result.IsOfflineError)
                    {
                        _offlineText.Text = result.ErrorMessage;
                        _offlineBanner.Visibility = Visibility.Visible;
                        _statusDot.Fill = new SolidColorBrush(Color.FromRgb(251, 191, 36));
                        _statusLabel.Text = PetI18n.T("Gemini-chan · Offline", "Gemini 娘 · 反重力未运行");
                    }
                    AppendMessage(false, result.ErrorMessage, true);
                }
            }
            catch (Exception ex)
            {
                AppendMessage(false, PetI18n.T("Send error: ", "发送出错：") + ex.Message, true);
            }
            finally
            {
                _isSending = false;
                _sendButton.IsEnabled = true;
                _thinkingRow.Visibility = Visibility.Collapsed;
                if (ThinkingStateChanged != null) ThinkingStateChanged(false);
                _inputBox.Focus();
            }
        }

        private void AppendMessage(bool isUser, string text, bool isWarning)
        {
            _chatScroll.Visibility = Visibility.Visible;

            Border bubble = new Border();
            bubble.CornerRadius = new CornerRadius(11);
            bubble.Padding = new Thickness(9, 6, 9, 6);
            bubble.Margin = isUser ? new Thickness(34, 0, 0, 6) : new Thickness(0, 0, 20, 6);
            bubble.HorizontalAlignment = isUser ? HorizontalAlignment.Right : HorizontalAlignment.Left;

            if (isUser)
            {
                bubble.Background = new LinearGradientBrush(
                    Color.FromArgb(210, 114, 92, 236),
                    Color.FromArgb(210, 152, 102, 240),
                    0.0);
            }
            else if (isWarning)
            {
                bubble.Background = new SolidColorBrush(Color.FromArgb(60, 251, 191, 36));
                bubble.BorderBrush = new SolidColorBrush(Color.FromArgb(120, 251, 191, 36));
                bubble.BorderThickness = new Thickness(1);
            }
            else
            {
                bubble.Background = new SolidColorBrush(Color.FromArgb(215, 32, 34, 62));
                bubble.BorderBrush = new SolidColorBrush(Color.FromArgb(90, 148, 128, 255));
                bubble.BorderThickness = new Thickness(1);
            }

            StackPanel content = new StackPanel();
            TextBlock tb = new TextBlock
            {
                Text = text,
                Foreground = isWarning
                    ? new SolidColorBrush(Color.FromRgb(255, 224, 166))
                    : new SolidColorBrush(Color.FromRgb(242, 240, 255)),
                FontSize = 12,
                TextWrapping = TextWrapping.Wrap,
                FontFamily = new FontFamily("Microsoft YaHei UI, Segoe UI")
            };
            content.Children.Add(tb);

            if (!isUser && !isWarning)
            {
                Button copyBtn = new Button
                {
                    Content = PetI18n.T("Copy", "复制"),
                    Background = Brushes.Transparent,
                    Foreground = new SolidColorBrush(Color.FromArgb(160, 196, 186, 255)),
                    BorderThickness = new Thickness(0),
                    FontSize = 10,
                    Margin = new Thickness(0, 4, 0, 0),
                    HorizontalAlignment = HorizontalAlignment.Right,
                    Cursor = Cursors.Hand
                };
                copyBtn.Template = CreateRoundedButtonTemplate(4);
                string captured = text;
                copyBtn.Click += delegate
                {
                    try
                    {
                        Clipboard.SetText(captured);
                        copyBtn.Content = PetI18n.T("Copied ✓", "已复制 ✓");
                    }
                    catch { }
                };
                content.Children.Add(copyBtn);
            }

            bubble.Child = content;
            _chatStack.Children.Add(bubble);

            // Keep chat compact (last 12 messages)
            while (_chatStack.Children.Count > 12)
            {
                _chatStack.Children.RemoveAt(0);
            }

            _chatScroll.ScrollToEnd();
        }
    }
}
