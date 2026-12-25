using StashLaunch.Shared;
using StashLaunch.Shell;
using System.Windows.Controls;
using System.Windows.Media;

namespace StashLaunch.Tests.Shell;

/// <summary>
/// <see cref="AppearAnimation"/> のテスト。
/// </summary>
public class AppearAnimationTests
{
    /// <summary>アニメーション効果が ON なら、濃さと位置を動かす。</summary>
    [Fact]
    public async Task Start_効果がONなら動かす()
    {
        using var worker = new StaWorker("AppearAnimationTests");

        var animated = await worker.RunAsync(() =>
        {
            var element = new Border();
            AppearAnimation.Start(element, animates: true);
            return (Opacity: element.HasAnimatedProperties, Offset: ((TranslateTransform)element.RenderTransform).HasAnimatedProperties);
        });

        animated.Should().Be((true, true));
    }

    /// <summary>アニメーション効果が OFF なら、何も変えない。</summary>
    [Fact]
    public async Task Start_効果がOFFなら動かさない()
    {
        using var worker = new StaWorker("AppearAnimationTests");

        var result = await worker.RunAsync(() =>
        {
            var element = new Border();
            AppearAnimation.Start(element, animates: false);
            return (Animated: element.HasAnimatedProperties, element.Opacity, IsMoved: element.RenderTransform is TranslateTransform);
        });

        result.Should().Be((false, 1.0, false));
    }
}
