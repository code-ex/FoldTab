using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace FoldTab.Controls;

public partial class AnimatedBlueBorder : System.Windows.Controls.UserControl
{
    private Storyboard? _rotateStoryboard;

    public static readonly DependencyProperty IsActiveProperty =
        DependencyProperty.Register(
            nameof(IsActive),
            typeof(bool),
            typeof(AnimatedBlueBorder),
            new PropertyMetadata(false, OnIsActiveChanged));

    public static readonly DependencyProperty CornerRadiusProperty =
        DependencyProperty.Register(
            nameof(CornerRadius),
            typeof(CornerRadius),
            typeof(AnimatedBlueBorder),
            new PropertyMetadata(new CornerRadius(12), OnCornerRadiusChanged));

    public static readonly DependencyProperty InnerCornerRadiusProperty =
        DependencyProperty.Register(
            nameof(InnerCornerRadius),
            typeof(CornerRadius),
            typeof(AnimatedBlueBorder),
            new PropertyMetadata(new CornerRadius(10)));

    public static readonly DependencyProperty TileContentProperty =
        DependencyProperty.Register(
            nameof(TileContent),
            typeof(object),
            typeof(AnimatedBlueBorder),
            new PropertyMetadata(null));

    public bool IsActive
    {
        get => (bool)GetValue(IsActiveProperty);
        set => SetValue(IsActiveProperty, value);
    }

    public CornerRadius CornerRadius
    {
        get => (CornerRadius)GetValue(CornerRadiusProperty);
        set => SetValue(CornerRadiusProperty, value);
    }

    public CornerRadius InnerCornerRadius
    {
        get => (CornerRadius)GetValue(InnerCornerRadiusProperty);
        set => SetValue(InnerCornerRadiusProperty, value);
    }

    public object? TileContent
    {
        get => GetValue(TileContentProperty);
        set => SetValue(TileContentProperty, value);
    }

    public AnimatedBlueBorder()
    {
        InitializeComponent();
        Loaded += (_, _) => UpdateVisualState(playPop: false);
        Unloaded += (_, _) => StopRotation();
        IsVisibleChanged += (_, _) =>
        {
            if (IsVisible && IsActive)
                StartRotation();
            else
                StopRotation();
        };
    }

    private static void OnIsActiveChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is AnimatedBlueBorder border)
            border.UpdateVisualState(playPop: (bool)e.NewValue && border.IsLoaded && border.IsVisible);
    }

    private static void OnCornerRadiusChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is AnimatedBlueBorder border && e.NewValue is CornerRadius cr)
        {
            border.InnerCornerRadius = new CornerRadius(
                Math.Max(0, cr.TopLeft - 2),
                Math.Max(0, cr.TopRight - 2),
                Math.Max(0, cr.BottomRight - 2),
                Math.Max(0, cr.BottomLeft - 2));
        }
    }

    private void UpdateVisualState(bool playPop)
    {
        if (!IsLoaded)
            return;

        if (IsActive)
        {
            GlowHalo.BeginAnimation(OpacityProperty, new DoubleAnimation(1.0, TimeSpan.FromMilliseconds(180)));
            InactiveFrame.BeginAnimation(OpacityProperty, new DoubleAnimation(0.0, TimeSpan.FromMilliseconds(150)));
            InnerSurface.Background = new SolidColorBrush(System.Windows.Media.Color.FromArgb(0xFF, 0x16, 0x22, 0x3D));
            ContentHost.BeginAnimation(OpacityProperty, new DoubleAnimation(1.0, TimeSpan.FromMilliseconds(160)));

            if (IsVisible)
                StartRotation();

            if (playPop)
            {
                var pop = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromMilliseconds(170) };
                pop.KeyFrames.Add(new EasingDoubleKeyFrame(0.95, KeyTime.FromTimeSpan(TimeSpan.Zero)));
                pop.KeyFrames.Add(new EasingDoubleKeyFrame(1.03, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(95))));
                pop.KeyFrames.Add(new EasingDoubleKeyFrame(1.0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(170))));
                PulseScale.BeginAnimation(ScaleTransform.ScaleXProperty, pop);
                PulseScale.BeginAnimation(ScaleTransform.ScaleYProperty, pop);
            }
        }
        else
        {
            StopRotation();
            GlowHalo.BeginAnimation(OpacityProperty, new DoubleAnimation(0.0, TimeSpan.FromMilliseconds(150)));
            InactiveFrame.BeginAnimation(OpacityProperty, new DoubleAnimation(1.0, TimeSpan.FromMilliseconds(150)));
            InnerSurface.Background = new SolidColorBrush(System.Windows.Media.Color.FromArgb(0xFF, 0x14, 0x19, 0x25));
            ContentHost.BeginAnimation(OpacityProperty, new DoubleAnimation(0.58, TimeSpan.FromMilliseconds(150)));
        }
    }

    private void StartRotation()
    {
        if (_rotateStoryboard is not null)
            return;

        var anim = new DoubleAnimation(0, 360, TimeSpan.FromSeconds(2.6))
        {
            RepeatBehavior = RepeatBehavior.Forever
        };
        Storyboard.SetTarget(anim, HaloAngle);
        Storyboard.SetTargetProperty(anim, new PropertyPath(RotateTransform.AngleProperty));

        _rotateStoryboard = new Storyboard();
        _rotateStoryboard.Children.Add(anim);
        _rotateStoryboard.Begin();
    }

    private void StopRotation()
    {
        if (_rotateStoryboard is null)
            return;

        _rotateStoryboard.Stop();
        _rotateStoryboard = null;
    }
}
