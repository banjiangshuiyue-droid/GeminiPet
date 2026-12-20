using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;

namespace GeminiPet.UI
{
    /// <summary>
    /// Lightweight zero-dependency WPF speech bubble supporting:
    /// - Smooth streaming typewriter text updates
    /// - Native Markdown rendering (**bold**, `inline code`, fenced ```code blocks``` with per-block copy, bullet lists)
    /// - Top action bar: Stop generation, History prev/next, Copy full text, Clear context, Close
    /// </summary>
    public sealed class BubbleView
    {
        private static readonly Regex InlineTokenRegex =
            new Regex(@"(\*\*[^*]+\*\*|`[^`]+`)", RegexOptions.Compiled);

        private readonly Border _root;
        private readonly DockPanel _header;
        private readonly TextBlock _headerTitle;
        private readonly Button _prevBtn;
        private readonly Button _nextBtn;
        private readonly Button _stopBtn;
        private readonly Button _speakBtn;
        private readonly Button _copyBtn;
        private readonly Button _clearCtxBtn;
        private readonly ScrollViewer _scroll;
        private readonly StackPanel _contentHost;
        private readonly TextBlock _plainTextBlock;

        private string _copyText = "";

        public Border RootElement => _root;
        public bool IsMouseOver => _root.IsMouseOver;

        public event Action? CloseRequested;
        public event Action? StopRequested;
        public event Action<string>? SpeakRequested;
        public event Action? ClearContextRequested;
        public event Action<int>? HistoryStepRequested;

        public BubbleView()
        {
            _root = new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(240, 17, 21, 54)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(210, 180, 133, 255)),
                BorderThickness = new Thickness(1.3),
                CornerRadius = new CornerRadius(14),
                Padding = new Thickness(11, 7, 11, 8),
                MaxWidth = 296,
                MinWidth = 110,
                Opacity = 0,
                IsHitTestVisible = false
            };

            var stack = new StackPanel();
            _header = new DockPanel
            {
                Margin = new Thickness(0, 0, 0, 5),
                Visibility = Visibility.Collapsed
            };

            var closeBtn = MakeHeaderIconBtn("×", "关闭气泡");
            closeBtn.FontSize = 13;
            closeBtn.Click += (_, _) => CloseRequested?.Invoke();
            DockPanel.SetDock(closeBtn, Dock.Right);
            _header.Children.Add(closeBtn);

            _clearCtxBtn = MakeHeaderIconBtn("🧹", "清空多轮对话记忆");
            _clearCtxBtn.Click += (_, _) => ClearContextRequested?.Invoke();
            DockPanel.SetDock(_clearCtxBtn, Dock.Right);
            _header.Children.Add(_clearCtxBtn);

            _copyBtn = new Button
            {
                Content = "📋 复制",
                ToolTip = "复制完整回答到剪贴板",
                Background = new SolidColorBrush(Color.FromArgb(145, 110, 82, 200)),
                Foreground = new SolidColorBrush(Color.FromRgb(242, 238, 255)),
                BorderThickness = new Thickness(0),
                FontSize = 10.5,
                Padding = new Thickness(6, 2, 6, 2),
                Margin = new Thickness(0, 0, 3, 0),
                Cursor = Cursors.Hand
            };
            _copyBtn.Click += (_, _) =>
            {
                try
                {
                    if (!string.IsNullOrEmpty(_copyText))
                    {
                        Clipboard.SetText(_copyText);
                        _copyBtn.Content = "已复制 ✓";
                    }
                }
                catch { }
            };
            DockPanel.SetDock(_copyBtn, Dock.Right);
            _header.Children.Add(_copyBtn);

            _speakBtn = MakeHeaderIconBtn("🔊", "朗读 / 停止朗读此回答");
            _speakBtn.Visibility = Visibility.Collapsed;
            _speakBtn.Click += (_, _) =>
            {
                if (!string.IsNullOrEmpty(_copyText)) SpeakRequested?.Invoke(_copyText);
            };
            DockPanel.SetDock(_speakBtn, Dock.Right);
            _header.Children.Add(_speakBtn);

            _stopBtn = new Button
            {
                Content = "⏹ 停止",
                ToolTip = "停止当前生成",
                Background = new SolidColorBrush(Color.FromArgb(170, 210, 72, 118)),
                Foreground = Brushes.White,
                BorderThickness = new Thickness(0),
                FontSize = 10.5,
                Padding = new Thickness(6, 2, 6, 2),
                Margin = new Thickness(0, 0, 3, 0),
                Cursor = Cursors.Hand,
                Visibility = Visibility.Collapsed
            };
            _stopBtn.Click += (_, _) => StopRequested?.Invoke();
            DockPanel.SetDock(_stopBtn, Dock.Right);
            _header.Children.Add(_stopBtn);

            _nextBtn = MakeHeaderIconBtn("▶", "下一条历史回复");
            _nextBtn.Visibility = Visibility.Collapsed;
            _nextBtn.Click += (_, _) => HistoryStepRequested?.Invoke(1);
            DockPanel.SetDock(_nextBtn, Dock.Right);
            _header.Children.Add(_nextBtn);

            _prevBtn = MakeHeaderIconBtn("◀", "上一条历史回复");
            _prevBtn.Visibility = Visibility.Collapsed;
            _prevBtn.Click += (_, _) => HistoryStepRequested?.Invoke(-1);
            DockPanel.SetDock(_prevBtn, Dock.Right);
            _header.Children.Add(_prevBtn);

            _headerTitle = new TextBlock
            {
                Text = "✦ Gemini 娘",
                Foreground = new SolidColorBrush(Color.FromRgb(154, 247, 255)),
                FontFamily = new FontFamily("Microsoft YaHei UI, Segoe UI"),
                FontSize = 10.5,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            _header.Children.Add(_headerTitle);
            stack.Children.Add(_header);

            _scroll = new ScrollViewer
            {
                MaxHeight = 185,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
            };

            _contentHost = new StackPanel();
            _plainTextBlock = new TextBlock
            {
                Foreground = new SolidColorBrush(Color.FromRgb(238, 235, 255)),
                FontFamily = new FontFamily("Microsoft YaHei UI, Segoe UI"),
                FontSize = 12.2,
                TextWrapping = TextWrapping.Wrap,
                TextAlignment = TextAlignment.Center
            };
            _contentHost.Children.Add(_plainTextBlock);
            _scroll.Content = _contentHost;
            stack.Children.Add(_scroll);

            _root.Child = stack;
        }

        private static Button MakeHeaderIconBtn(string content, string tooltip)
        {
            return new Button
            {
                Content = content,
                ToolTip = tooltip,
                Background = Brushes.Transparent,
                Foreground = new SolidColorBrush(Color.FromRgb(196, 188, 242)),
                BorderThickness = new Thickness(0),
                FontSize = 11,
                Padding = new Thickness(4, 1, 4, 1),
                Margin = new Thickness(0, 0, 2, 0),
                Cursor = Cursors.Hand
            };
        }

        public void ShowSimple(string text)
        {
            _header.Visibility = Visibility.Collapsed;
            _copyText = "";
            _contentHost.Children.Clear();
            _plainTextBlock.Text = text;
            _plainTextBlock.TextAlignment = TextAlignment.Center;
            _contentHost.Children.Add(_plainTextBlock);
            _scroll.ScrollToTop();
        }

        public void BeginStreaming(string statusTitle, string initialPlaceholder)
        {
            _header.Visibility = Visibility.Visible;
            _headerTitle.Text = statusTitle;
            _stopBtn.Visibility = Visibility.Visible;
            _speakBtn.Visibility = Visibility.Collapsed;
            _copyBtn.Visibility = Visibility.Collapsed;
            _clearCtxBtn.Visibility = Visibility.Collapsed;
            _prevBtn.Visibility = Visibility.Collapsed;
            _nextBtn.Visibility = Visibility.Collapsed;
            _copyText = "";

            _contentHost.Children.Clear();
            _plainTextBlock.Text = initialPlaceholder;
            _plainTextBlock.TextAlignment = TextAlignment.Left;
            _contentHost.Children.Add(_plainTextBlock);
            _scroll.ScrollToTop();
        }

        public void UpdateStreamingText(string currentText, string? statusTitle = null)
        {
            if (statusTitle != null) _headerTitle.Text = statusTitle;
            _plainTextBlock.Text = currentText + " ▍";
            _scroll.ScrollToEnd();
        }

        public void SetSpeakingVisual(bool isSpeaking)
        {
            _speakBtn.Content = isSpeaking ? "🔇" : "🔊";
            _speakBtn.ToolTip = isSpeaking ? "停止朗读" : "朗读此回答";
        }

        public void ShowMarkdownReply(
            string markdown,
            int memoryTurnPairs,
            int historyIndex,
            int historyTotal)
        {
            _header.Visibility = Visibility.Visible;
            _stopBtn.Visibility = Visibility.Collapsed;
            _speakBtn.Visibility = Visibility.Visible;
            _copyBtn.Visibility = Visibility.Visible;
            _copyBtn.Content = "📋 复制";
            _clearCtxBtn.Visibility = memoryTurnPairs > 0 ? Visibility.Visible : Visibility.Collapsed;

            bool showNav = historyTotal > 1;
            _prevBtn.Visibility = showNav ? Visibility.Visible : Visibility.Collapsed;
            _nextBtn.Visibility = showNav ? Visibility.Visible : Visibility.Collapsed;
            _prevBtn.IsEnabled = historyIndex > 0;
            _nextBtn.IsEnabled = historyIndex >= 0 && historyIndex < historyTotal - 1;
            _prevBtn.Opacity = _prevBtn.IsEnabled ? 1.0 : 0.35;
            _nextBtn.Opacity = _nextBtn.IsEnabled ? 1.0 : 0.35;

            string ctxBadge = memoryTurnPairs > 0 ? $" · {memoryTurnPairs}轮记忆" : "";
            string navBadge = showNav && historyIndex >= 0 ? $" ({historyIndex + 1}/{historyTotal})" : "";
            _headerTitle.Text = $"✦ Gemini 娘{ctxBadge}{navBadge}";

            _copyText = markdown;
            RenderMarkdown(markdown);
            _scroll.ScrollToTop();
        }

        private void RenderMarkdown(string markdown)
        {
            _contentHost.Children.Clear();
            string[] lines = markdown.Replace("\r\n", "\n").Split('\n');
            bool inCode = false;
            string codeLang = "";
            var codeBuf = new StringBuilder();
            var paraBuf = new List<string>();

            void FlushParagraph()
            {
                if (paraBuf.Count == 0) return;
                var tb = new TextBlock
                {
                    Foreground = new SolidColorBrush(Color.FromRgb(238, 235, 255)),
                    FontFamily = new FontFamily("Microsoft YaHei UI, Segoe UI"),
                    FontSize = 12.2,
                    TextWrapping = TextWrapping.Wrap,
                    LineHeight = 18.5,
                    Margin = new Thickness(0, 0, 0, 4)
                };

                for (int i = 0; i < paraBuf.Count; i++)
                {
                    if (i > 0) tb.Inlines.Add(new LineBreak());
                    string line = paraBuf[i];
                    if (line.StartsWith("- ") || line.StartsWith("* "))
                    {
                        tb.Inlines.Add(new Run("• ") { Foreground = new SolidColorBrush(Color.FromRgb(154, 247, 255)), FontWeight = FontWeights.Bold });
                        AppendInlineMarkdown(tb.Inlines, line.Substring(2));
                    }
                    else if (line.StartsWith("### ") || line.StartsWith("## ") || line.StartsWith("# "))
                    {
                        string heading = line.TrimStart('#', ' ');
                        tb.Inlines.Add(new Run(heading)
                        {
                            Foreground = new SolidColorBrush(Color.FromRgb(196, 155, 255)),
                            FontWeight = FontWeights.SemiBold
                        });
                    }
                    else
                    {
                        AppendInlineMarkdown(tb.Inlines, line);
                    }
                }
                _contentHost.Children.Add(tb);
                paraBuf.Clear();
            }

            void FlushCodeBlock()
            {
                string code = codeBuf.ToString().TrimEnd('\n');
                codeBuf.Clear();
                if (code.Length == 0) return;

                var card = new Border
                {
                    Background = new SolidColorBrush(Color.FromRgb(11, 14, 34)),
                    BorderBrush = new SolidColorBrush(Color.FromArgb(140, 130, 110, 210)),
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(8),
                    Padding = new Thickness(8, 5, 8, 6),
                    Margin = new Thickness(0, 2, 0, 5)
                };

                var sp = new StackPanel();
                var topBar = new DockPanel { Margin = new Thickness(0, 0, 0, 3) };
                var copyCodeBtn = new Button
                {
                    Content = "复制代码",
                    Background = new SolidColorBrush(Color.FromArgb(120, 96, 78, 178)),
                    Foreground = new SolidColorBrush(Color.FromRgb(230, 226, 255)),
                    BorderThickness = new Thickness(0),
                    FontSize = 9.5,
                    Padding = new Thickness(5, 1, 5, 1),
                    Cursor = Cursors.Hand
                };
                string capturedCode = code;
                copyCodeBtn.Click += (_, _) =>
                {
                    try { Clipboard.SetText(capturedCode); copyCodeBtn.Content = "已复制 ✓"; } catch { }
                };
                DockPanel.SetDock(copyCodeBtn, Dock.Right);
                topBar.Children.Add(copyCodeBtn);
                topBar.Children.Add(new TextBlock
                {
                    Text = string.IsNullOrWhiteSpace(codeLang) ? "code" : codeLang,
                    Foreground = new SolidColorBrush(Color.FromRgb(145, 160, 215)),
                    FontFamily = new FontFamily("Consolas, Segoe UI"),
                    FontSize = 9.5,
                    VerticalAlignment = VerticalAlignment.Center
                });
                sp.Children.Add(topBar);

                sp.Children.Add(new TextBlock
                {
                    Text = code,
                    Foreground = new SolidColorBrush(Color.FromRgb(186, 236, 255)),
                    FontFamily = new FontFamily("Consolas, Courier New"),
                    FontSize = 11.2,
                    TextWrapping = TextWrapping.Wrap
                });
                card.Child = sp;
                _contentHost.Children.Add(card);
            }

            foreach (string raw in lines)
            {
                string trimmed = raw.TrimStart();
                if (trimmed.StartsWith("```"))
                {
                    if (!inCode)
                    {
                        FlushParagraph();
                        inCode = true;
                        codeLang = trimmed.Substring(3).Trim();
                    }
                    else
                    {
                        inCode = false;
                        FlushCodeBlock();
                        codeLang = "";
                    }
                    continue;
                }

                if (inCode)
                {
                    codeBuf.AppendLine(raw);
                }
                else if (string.IsNullOrWhiteSpace(raw))
                {
                    FlushParagraph();
                }
                else
                {
                    paraBuf.Add(raw);
                }
            }

            if (inCode) FlushCodeBlock();
            FlushParagraph();

            if (_contentHost.Children.Count == 0)
            {
                _plainTextBlock.Text = markdown;
                _plainTextBlock.TextAlignment = TextAlignment.Left;
                _contentHost.Children.Add(_plainTextBlock);
            }
        }

        private static void AppendInlineMarkdown(InlineCollection inlines, string line)
        {
            int lastIdx = 0;
            foreach (Match m in InlineTokenRegex.Matches(line))
            {
                if (m.Index > lastIdx)
                {
                    inlines.Add(new Run(line.Substring(lastIdx, m.Index - lastIdx)));
                }

                string token = m.Value;
                if (token.StartsWith("**") && token.EndsWith("**") && token.Length > 4)
                {
                    inlines.Add(new Run(token.Substring(2, token.Length - 4))
                    {
                        FontWeight = FontWeights.Bold,
                        Foreground = new SolidColorBrush(Color.FromRgb(255, 245, 215))
                    });
                }
                else if (token.StartsWith("`") && token.EndsWith("`") && token.Length > 2)
                {
                    inlines.Add(new Run(" " + token.Substring(1, token.Length - 2) + " ")
                    {
                        FontFamily = new FontFamily("Consolas, Courier New"),
                        FontSize = 11.3,
                        Background = new SolidColorBrush(Color.FromArgb(145, 36, 44, 96)),
                        Foreground = new SolidColorBrush(Color.FromRgb(154, 247, 255))
                    });
                }
                else
                {
                    inlines.Add(new Run(token));
                }

                lastIdx = m.Index + m.Length;
            }

            if (lastIdx < line.Length)
            {
                inlines.Add(new Run(line.Substring(lastIdx)));
            }
        }
    }
}
