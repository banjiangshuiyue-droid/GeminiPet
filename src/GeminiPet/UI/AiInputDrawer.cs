using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace GeminiPet.UI
{
    public sealed class PendingImageAttachment
    {
        public required byte[] JpegBytes { get; init; }
        public required BitmapSource PreviewBitmap { get; init; }
        public string Label { get; init; } = "截图已就绪 · 直接回车识别或输入问题";
    }

    public sealed class PendingTextAttachment
    {
        public required string FileName { get; init; }
        public required string Content { get; init; }
        public bool Truncated { get; init; }
        public string DisplayLabel { get; init; } = "";
    }

    /// <summary>
    /// Inline mini AI chat input drawer supporting:
    /// - Text prompts
    /// - Image attachments (screenshot / dropped image / Ctrl+V clipboard image)
    /// - Dropped text/code/log file attachments with 1-click quick prompt chips
    /// </summary>
    public sealed class AiInputDrawer
    {
        private readonly Border _card;
        private readonly Border _attachBar;
        private readonly Image _thumbImage;
        private readonly TextBlock _attachLabel;
        private readonly StackPanel _textQuickChips;
        private readonly TextBox _inputBox;
        private readonly TextBlock _placeholder;

        private PendingImageAttachment? _imageAttachment;
        private PendingTextAttachment? _textAttachment;

        public Border RootElement => _card;
        public bool IsOpen { get; private set; }

        public event Action<string, PendingImageAttachment?, PendingTextAttachment?>? Submitted;
        public event Action? Closed;

        public AiInputDrawer()
        {
            _card = new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(246, 16, 20, 50)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(220, 180, 133, 255)),
                BorderThickness = new Thickness(1.3),
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(6, 5, 6, 5),
                Width = 278,
                Visibility = Visibility.Collapsed
            };

            var rootStack = new StackPanel();

            // Optional image or file attachment bar
            _attachBar = new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(160, 28, 34, 78)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(130, 154, 247, 255)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(5, 3, 5, 3),
                Margin = new Thickness(0, 0, 0, 5),
                Visibility = Visibility.Collapsed
            };
            var attachStack = new StackPanel();
            var attachDock = new DockPanel();
            var clearBtn = new Button
            {
                Content = "×",
                ToolTip = "移除附件",
                Background = Brushes.Transparent,
                Foreground = new SolidColorBrush(Color.FromRgb(210, 202, 245)),
                BorderThickness = new Thickness(0),
                FontSize = 13,
                Padding = new Thickness(4, 0, 2, 0),
                Cursor = Cursors.Hand
            };
            clearBtn.Click += (_, _) => ClearAttachments();
            DockPanel.SetDock(clearBtn, Dock.Right);
            attachDock.Children.Add(clearBtn);

            _thumbImage = new Image
            {
                Width = 40,
                Height = 28,
                Stretch = Stretch.UniformToFill,
                Margin = new Thickness(0, 0, 6, 0),
                Visibility = Visibility.Collapsed
            };
            DockPanel.SetDock(_thumbImage, Dock.Left);
            attachDock.Children.Add(_thumbImage);

            _attachLabel = new TextBlock
            {
                Text = "附件已就绪",
                Foreground = new SolidColorBrush(Color.FromRgb(186, 232, 255)),
                FontFamily = new FontFamily("Microsoft YaHei UI, Segoe UI"),
                FontSize = 10.5,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            attachDock.Children.Add(_attachLabel);
            attachStack.Children.Add(attachDock);

            _textQuickChips = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Margin = new Thickness(0, 4, 0, 1),
                Visibility = Visibility.Collapsed
            };
            _textQuickChips.Children.Add(MakeChip("📝 总结要点", () => SubmitWithPreset("请用简洁中文总结这个文件的核心内容和关键要点：")));
            _textQuickChips.Children.Add(MakeChip("🐛 分析报错/Bug", () => SubmitWithPreset("请帮我分析这个文件里的潜在报错、Bug 或可优化的地方，并给出修复建议：")));
            _textQuickChips.Children.Add(MakeChip("🔍 通俗解释", () => SubmitWithPreset("请用通俗易懂的中文向我解释这个文件做了什么：")));
            attachStack.Children.Add(_textQuickChips);

            _attachBar.Child = attachStack;
            rootStack.Children.Add(_attachBar);

            // Input + send row
            var aiGrid = new Grid();
            aiGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            aiGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var inputOverlay = new Grid();
            _inputBox = new TextBox
            {
                Background = new SolidColorBrush(Color.FromRgb(26, 31, 72)),
                Foreground = new SolidColorBrush(Color.FromRgb(242, 240, 255)),
                BorderThickness = new Thickness(0),
                Padding = new Thickness(6, 4, 6, 4),
                FontSize = 12,
                CaretBrush = Brushes.White,
                VerticalContentAlignment = VerticalAlignment.Center
            };
            _inputBox.PreviewKeyDown += OnInputKeyDown;
            _inputBox.TextChanged += (_, _) => UpdatePlaceholderVisibility();
            inputOverlay.Children.Add(_inputBox);

            _placeholder = new TextBlock
            {
                Text = "问点什么… (可 Ctrl+V 贴图)",
                Foreground = new SolidColorBrush(Color.FromArgb(145, 185, 180, 225)),
                FontFamily = new FontFamily("Microsoft YaHei UI, Segoe UI"),
                FontSize = 11.2,
                Margin = new Thickness(7, 0, 4, 0),
                VerticalAlignment = VerticalAlignment.Center,
                IsHitTestVisible = false
            };
            inputOverlay.Children.Add(_placeholder);

            Grid.SetColumn(inputOverlay, 0);
            aiGrid.Children.Add(inputOverlay);

            var sendBtn = new Button
            {
                Content = "发送",
                Background = new SolidColorBrush(Color.FromRgb(176, 130, 255)),
                Foreground = new SolidColorBrush(Color.FromRgb(16, 12, 36)),
                FontWeight = FontWeights.SemiBold,
                FontSize = 11.5,
                BorderThickness = new Thickness(0),
                Padding = new Thickness(8, 3, 8, 3),
                Margin = new Thickness(5, 0, 0, 0),
                Cursor = Cursors.Hand
            };
            sendBtn.Click += (_, _) => TriggerSubmit();
            Grid.SetColumn(sendBtn, 1);
            aiGrid.Children.Add(sendBtn);

            rootStack.Children.Add(aiGrid);
            _card.Child = rootStack;
        }

        private static Button MakeChip(string label, Action onClick)
        {
            var btn = new Button
            {
                Content = label,
                Background = new SolidColorBrush(Color.FromArgb(150, 90, 74, 175)),
                Foreground = new SolidColorBrush(Color.FromRgb(240, 236, 255)),
                BorderThickness = new Thickness(0),
                FontSize = 10,
                Padding = new Thickness(6, 2, 6, 2),
                Margin = new Thickness(0, 0, 4, 0),
                Cursor = Cursors.Hand
            };
            btn.Click += (_, _) => onClick();
            return btn;
        }

        public void Open(PendingImageAttachment? imageAtt = null, PendingTextAttachment? textAtt = null)
        {
            IsOpen = true;
            if (imageAtt != null) SetImageAttachment(imageAtt);
            else if (textAtt != null) SetTextAttachment(textAtt);
            _card.Visibility = Visibility.Visible;
            UpdatePlaceholderVisibility();
            _inputBox.Focus();
            Keyboard.Focus(_inputBox);
        }

        public void Close()
        {
            IsOpen = false;
            _card.Visibility = Visibility.Collapsed;
            ClearAttachments();
            _inputBox.Text = "";
            Closed?.Invoke();
        }

        public void SetImageAttachment(PendingImageAttachment attachment)
        {
            _textAttachment = null;
            _imageAttachment = attachment;
            _thumbImage.Source = attachment.PreviewBitmap;
            _thumbImage.Visibility = Visibility.Visible;
            _textQuickChips.Visibility = Visibility.Collapsed;
            _attachLabel.Text = attachment.Label;
            _attachBar.Visibility = Visibility.Visible;
            _placeholder.Text = "直接回车识别图片，或输入你的问题…";
            UpdatePlaceholderVisibility();
        }

        public void SetTextAttachment(PendingTextAttachment attachment)
        {
            _imageAttachment = null;
            _textAttachment = attachment;
            _thumbImage.Source = null;
            _thumbImage.Visibility = Visibility.Collapsed;
            _textQuickChips.Visibility = Visibility.Visible;
            _attachLabel.Text = attachment.DisplayLabel;
            _attachBar.Visibility = Visibility.Visible;
            _placeholder.Text = "点上方快捷按钮，或输入针对此文件的问题…";
            UpdatePlaceholderVisibility();
        }

        public void ClearAttachments()
        {
            _imageAttachment = null;
            _textAttachment = null;
            _thumbImage.Source = null;
            _thumbImage.Visibility = Visibility.Collapsed;
            _textQuickChips.Visibility = Visibility.Collapsed;
            _attachBar.Visibility = Visibility.Collapsed;
            _placeholder.Text = "问点什么… (可 Ctrl+V 贴图)";
            UpdatePlaceholderVisibility();
        }

        private void UpdatePlaceholderVisibility()
        {
            _placeholder.Visibility = string.IsNullOrEmpty(_inputBox.Text) ? Visibility.Visible : Visibility.Collapsed;
        }

        private void OnInputKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
            {
                TriggerSubmit();
                e.Handled = true;
            }
            else if (e.Key == Key.Escape)
            {
                Close();
                e.Handled = true;
            }
            else if (e.Key == Key.V && (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
            {
                if (TryAttachClipboardImage())
                {
                    e.Handled = true;
                }
            }
        }

        private bool TryAttachClipboardImage()
        {
            try
            {
                if (!Clipboard.ContainsImage()) return false;
                BitmapSource? img = Clipboard.GetImage();
                if (img == null) return false;

                byte[] jpeg = EncodeBitmapSourceToJpeg(img, maxEdge: 1280);
                if (jpeg.Length == 0) return false;

                SetImageAttachment(new PendingImageAttachment
                {
                    JpegBytes = jpeg,
                    PreviewBitmap = img,
                    Label = "📋 已粘贴剪贴板图片 · 回车发送"
                });
                return true;
            }
            catch
            {
                return false;
            }
        }

        public static byte[] EncodeBitmapSourceToJpeg(BitmapSource src, int maxEdge)
        {
            BitmapSource target = src;
            if (src.PixelWidth > maxEdge || src.PixelHeight > maxEdge)
            {
                double scale = Math.Min((double)maxEdge / src.PixelWidth, (double)maxEdge / src.PixelHeight);
                var tb = new TransformedBitmap(src, new ScaleTransform(scale, scale));
                tb.Freeze();
                target = tb;
            }

            var encoder = new JpegBitmapEncoder { QualityLevel = 88 };
            encoder.Frames.Add(BitmapFrame.Create(target));
            using var ms = new MemoryStream();
            encoder.Save(ms);
            return ms.ToArray();
        }

        private void SubmitWithPreset(string presetPrompt)
        {
            PendingImageAttachment? imgAtt = _imageAttachment;
            PendingTextAttachment? txtAtt = _textAttachment;
            _inputBox.Text = "";
            IsOpen = false;
            _card.Visibility = Visibility.Collapsed;
            ClearAttachments();
            Submitted?.Invoke(presetPrompt, imgAtt, txtAtt);
        }

        private void TriggerSubmit()
        {
            string text = (_inputBox.Text ?? "").Trim();
            PendingImageAttachment? imgAtt = _imageAttachment;
            PendingTextAttachment? txtAtt = _textAttachment;
            if (string.IsNullOrEmpty(text) && imgAtt == null && txtAtt == null) return;

            _inputBox.Text = "";
            IsOpen = false;
            _card.Visibility = Visibility.Collapsed;
            ClearAttachments();
            Submitted?.Invoke(text, imgAtt, txtAtt);
        }
    }
}
