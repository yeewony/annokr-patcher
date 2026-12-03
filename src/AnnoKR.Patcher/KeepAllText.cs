using System.Windows;
using System.Collections.Generic;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using AnnoKR.Core.Ui;

namespace AnnoKR.Patcher
{
    /// <summary>Wrapping text that breaks lines only at spaces (Korean keep-all): one WrapPanel per line ('\n'),
    /// one non-wrapping TextBlock per word. Font and colour are inherited (set TextElement.* on this panel).
    /// Collapses itself when Text is empty. UI Automation sees one Text element named with the whole text.
    /// A single word wider than the line wraps inside itself (TextWrapping.Wrap only takes effect then).</summary>
    public class KeepAllText : TextPanel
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
            AutomationProperties.SetName(this, text ?? "");
            Visibility = string.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;
            if (string.IsNullOrEmpty(text)) return;
            foreach (var line in text.Replace("\r", "").Split('\n'))
            {
                var row = new WrapPanel();
                var words = KeepAll.Words(line);
                for (int i = 0; i < words.Count; i++)
                {
                    var tb = new TextBlock { Text = i < words.Count - 1 ? words[i] + " " : words[i], TextWrapping = TextWrapping.Wrap };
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

    /// <summary>A panel of TextBlocks that together show one text: UI Automation sees a single Text element
    /// (name from AutomationProperties.Name) and not the pieces.</summary>
    public class TextPanel : StackPanel
    {
        protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

        sealed class Peer : FrameworkElementAutomationPeer
        {
            public Peer(TextPanel owner) : base(owner) { }
            protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Text;
            protected override string GetClassNameCore() => Owner.GetType().Name;
            protected override List<AutomationPeer> GetChildrenCore() => null;
        }
    }
}
