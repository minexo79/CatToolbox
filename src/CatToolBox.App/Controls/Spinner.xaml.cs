using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace CatToolBox.App.Controls;

public partial class Spinner : UserControl
{
    public Spinner()
    {
        InitializeComponent();
        // Animates only while it can be seen.
        IsVisibleChanged += (_, e) => Turn.BeginAnimation(RotateTransform.AngleProperty, (bool)e.NewValue
            ? new DoubleAnimation(0, 360, TimeSpan.FromSeconds(1)) { RepeatBehavior = RepeatBehavior.Forever }
            : null);
    }
}
