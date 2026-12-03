using System.Windows;
using System.Windows.Controls;
using AnnoKR.Core.Ui;

namespace AnnoKR.Patcher
{
    /// <summary>Wrapping text that breaks lines only at spaces (Korean keep-all): one WrapPanel per line ('\n'),
    /// one non-wrapping TextBlock per word. Font and colour are inherited (set TextElement.* on this panel).
    /// Collapses itself when Text is empty.</summary>
    public class KeepAllText : StackPanel
    {
        public static readonly DependencyProperty TextProperty = DependencyProperty.Register(
            "Text", typeof(string), typeof(KeepAllText), new PropertyMetadata(null, (d, e) => ((KeepAllText)d).Rebuild()));

        public static readonly DependencyProperty LineHeightProperty = DependencyProperty.Register(
            "LineHeight", typeof(double), typeof(KeepAllText), new PropertyMetadata(double.NaN, (d, e) => ((KeepAllText)d).Rebuild()));

        public string Text { get => (string)GetValue(TextProperty); set => SetValue(TextProperty, value); }
        public double LineHeight { get => (double)GetValue(LineHeightProperty); set => SetValue(LineHeightProperty, value); }

        void Rebuild()
        {
            Children.Clear();
            var text = Text;
            Visibility = string.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;
            if (string.IsNullOrEmpty(text)) return;
            foreach (var line in text.Replace("\r", "").Split('\n'))
            {
                var row = new WrapPanel();
                var words = KeepAll.Words(line);
                for (int i = 0; i < words.Count; i++)
                {
                    var tb = new TextBlock { Text = i < words.Count - 1 ? words[i] + " " : words[i] };
                    if (!double.IsNaN(LineHeight))
                    {
                        tb.LineHeight = LineHeight;
                        tb.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
                    }
                    row.Children.Add(tb);
                }
                Children.Add(row);
            }
        }
    }
}
