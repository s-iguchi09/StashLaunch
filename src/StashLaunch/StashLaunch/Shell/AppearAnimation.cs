using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace StashLaunch.Shell;

/// <summary>
/// 要素が見えるようになったときに、薄い状態から少し上へ動かしながら出す添付プロパティ。
/// </summary>
/// <remarks>
/// 見えなくなる側は動かさず、すぐに消す。両方を重ねると、文字が重なって読みにくいため。
/// Windows の「アニメーション効果」が OFF のときは動かさない。
/// </remarks>
public static class AppearAnimation
{
    /// <summary>見えるようになったときに動かすかどうか。</summary>
    public static readonly DependencyProperty IsEnabledProperty = DependencyProperty.RegisterAttached(
        "IsEnabled", typeof(bool), typeof(AppearAnimation), new PropertyMetadata(false, OnIsEnabledChanged));

    /// <summary>動かす長さ。続けて打つ文字の結果を待たせないよう、短くする。</summary>
    private static readonly Duration Length = TimeSpan.FromMilliseconds(150);

    /// <summary>動き始めの濃さ。最初の画面から内容が読めるよう、0 にはしない。</summary>
    private const double StartOpacity = 0.3;

    /// <summary>動き始めの、下へのずれ。</summary>
    private const double StartOffset = 8;

    /// <summary>
    /// <see cref="IsEnabledProperty"/> を読む。
    /// </summary>
    /// <param name="element">対象の要素。</param>
    /// <returns>見えるようになったときに動かすかどうか。</returns>
    public static bool GetIsEnabled(UIElement element) => (bool)element.GetValue(IsEnabledProperty);

    /// <summary>
    /// <see cref="IsEnabledProperty"/> を設定する。
    /// </summary>
    /// <param name="element">対象の要素。</param>
    /// <param name="value">見えるようになったときに動かすかどうか。</param>
    public static void SetIsEnabled(UIElement element, bool value) => element.SetValue(IsEnabledProperty, value);

    /// <summary>
    /// 見えるようになった要素を動かす。終わると、元の濃さと位置に戻る。
    /// </summary>
    /// <param name="element">対象の要素。</param>
    /// <param name="animates">Windows の設定で、アニメーションを使うかどうか。</param>
    internal static void Start(UIElement element, bool animates)
    {
        if (!animates)
            return;

        if (element.RenderTransform is not TranslateTransform { IsFrozen: false } offset)
            element.RenderTransform = offset = new TranslateTransform();

        element.BeginAnimation(UIElement.OpacityProperty, CreateAnimation(StartOpacity));
        offset.BeginAnimation(TranslateTransform.YProperty, CreateAnimation(StartOffset));
    }

    /// <summary>
    /// 指定の値から、元の値までのアニメーションを作る。
    /// </summary>
    /// <param name="from">始めの値。</param>
    /// <returns>アニメーション。</returns>
    private static DoubleAnimation CreateAnimation(double from) => new()
    {
        From = from,
        Duration = Length,
        EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
        FillBehavior = FillBehavior.Stop,
    };

    /// <summary>
    /// 見えるようになったことの購読を始めるか、やめる。
    /// </summary>
    /// <param name="sender">対象の要素。</param>
    /// <param name="e">変更の内容。</param>
    private static void OnIsEnabledChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e)
    {
        if (sender is not UIElement element)
            return;

        element.IsVisibleChanged -= OnIsVisibleChanged;
        if ((bool)e.NewValue)
            element.IsVisibleChanged += OnIsVisibleChanged;
    }

    /// <summary>
    /// 見えるようになったら動かす。
    /// </summary>
    /// <param name="sender">対象の要素。</param>
    /// <param name="e">変更の内容。</param>
    private static void OnIsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        // 設定は、変えたらすぐ従えるよう、動かすたびに読む(WPF が変更を受け取って値を更新する)
        if ((bool)e.NewValue)
            Start((UIElement)sender, SystemParameters.ClientAreaAnimation);
    }
}
