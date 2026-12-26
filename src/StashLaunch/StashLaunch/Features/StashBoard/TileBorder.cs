using System.Windows.Automation.Peers;
using System.Windows.Controls;

namespace StashLaunch.Features.StashBoard;

/// <summary>
/// グリッドのマスの枠。<see cref="Border"/> のままだと、付けた名前や起動するキーが読み上げのソフトに伝わらないので、伝わるようにする。
/// </summary>
public sealed class TileBorder : Border
{
    /// <summary>
    /// 読み上げのソフトに伝えるための部品を作る。
    /// </summary>
    /// <returns>部品。</returns>
    protected override AutomationPeer OnCreateAutomationPeer() => new TileBorderAutomationPeer(this);

    /// <summary>
    /// マスを、一覧の 1 項目として読み上げのソフトに伝える。空きのマスと、検索中などで隠れているマスは伝えない。
    /// </summary>
    /// <param name="owner">マスの枠。</param>
    private sealed class TileBorderAutomationPeer(TileBorder owner) : FrameworkElementAutomationPeer(owner)
    {
        /// <summary>
        /// 要素の種類を返す。
        /// </summary>
        /// <returns>一覧の項目。</returns>
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.ListItem;

        /// <summary>
        /// 要素のクラス名を返す。
        /// </summary>
        /// <returns>クラス名。</returns>
        protected override string GetClassNameCore() => nameof(TileBorder);

        /// <summary>
        /// 操作できる要素として伝えるかどうかを返す。
        /// </summary>
        /// <returns>見えていて、項目のあるマスなら <see langword="true"/>。</returns>
        protected override bool IsControlElementCore() => base.IsControlElementCore() && GetNameCore().Length > 0;

        /// <summary>
        /// 内容のある要素として伝えるかどうかを返す。
        /// </summary>
        /// <returns>見えていて、項目のあるマスなら <see langword="true"/>。</returns>
        protected override bool IsContentElementCore() => IsControlElementCore();
    }
}
