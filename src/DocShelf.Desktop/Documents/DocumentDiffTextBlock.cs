using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;
using System;
using System.Globalization;

namespace DocShelf.Desktop
{
    public sealed class DocumentDiffTextBlock : SelectableTextBlock
    {
        public static readonly StyledProperty<IBrush?> HighlightBrushProperty =
            AvaloniaProperty.Register<DocumentDiffTextBlock, IBrush?>(nameof(HighlightBrush));
        public static readonly StyledProperty<IBrush?> MarkerBrushProperty =
            AvaloniaProperty.Register<DocumentDiffTextBlock, IBrush?>(nameof(MarkerBrush));
        private int[] _lineStarts = Array.Empty<int>();
        private bool[] _changedLines = Array.Empty<bool>();

        static DocumentDiffTextBlock()
        {
            AffectsRender<DocumentDiffTextBlock>(HighlightBrushProperty, MarkerBrushProperty);
        }

        public IBrush? HighlightBrush
        {
            get => GetValue(HighlightBrushProperty);
            set => SetValue(HighlightBrushProperty, value);
        }

        public IBrush? MarkerBrush
        {
            get => GetValue(MarkerBrushProperty);
            set => SetValue(MarkerBrushProperty, value);
        }

        public string Marker { get; set; } = "+";
        protected override Type StyleKeyOverride => typeof(SelectableTextBlock);

        internal void SetLines(string[] lines, bool[] changedLines, string? missingText = null)
        {
            ClearSelection();
            _changedLines = changedLines;
            _lineStarts = new int[lines.Length];
            for (int index = 1; index < lines.Length; index++)
            {
                _lineStarts[index] = _lineStarts[index - 1] + lines[index - 1].Length + 1;
            }
            Text = lines.Length == 0 ? missingText : string.Join("\n", lines);
            InvalidateVisual();
        }

        protected override void RenderTextLayout(DrawingContext context, Point origin)
        {
            if (_lineStarts.Length > 0 && HighlightBrush is { } background)
            {
                int logicalLine = 0;
                double top = origin.Y;
                FormattedText? marker = null;
                foreach (TextLine visualLine in TextLayout.TextLines)
                {
                    // Wrapped visual lines share the change flag of their source line.
                    int textOffset = visualLine.FirstTextSourceIndex;
                    while (logicalLine + 1 < _lineStarts.Length && _lineStarts[logicalLine + 1] <= textOffset)
                    {
                        logicalLine++;
                    }

                    if (_changedLines[logicalLine])
                    {
                        context.FillRectangle(background, new Rect(0, top, Bounds.Width, visualLine.Height), 0);
                        if (textOffset == _lineStarts[logicalLine] && MarkerBrush is { } foreground)
                        {
                            marker ??= new FormattedText(Marker, CultureInfo.CurrentCulture, Avalonia.Media.FlowDirection.LeftToRight,
                                new Typeface(FontFamily, FontStyle, FontWeight.SemiBold, FontStretch), FontSize, foreground);
                            context.DrawText(marker, new Point((origin.X - marker.Width) / 2, top + (visualLine.Height - marker.Height) / 2));
                        }
                    }
                    top += visualLine.Height;
                }
            }

            base.RenderTextLayout(context, origin);
        }
    }
}
