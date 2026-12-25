using Microsoft.Win32;
using Microsoft.Extensions.Logging.Abstractions;
using StashLaunch.Features.ContextMenu;

namespace StashLaunch.Tests.Features.ContextMenu;

/// <summary>
/// 右クリックメニューの切り替えのテスト。
/// </summary>
public class SetContextMenuEnabledCommandTests
{
    /// <summary>Windows の処理が戻らなくても、切り替わっていればできたとする。</summary>
    [Fact]
    public async Task Handle_戻らなくても切り替わっていればできたとする()
    {
        var package = new FakePackage { HangAfterChange = true };

        var result = await CreateHandler(package).HandleAsync(new SetContextMenuEnabledCommand(true), default);

        result.Succeeded.Should().BeTrue();
        package.Registered.Should().BeTrue();
    }

    /// <summary>戻らず、切り替わってもいなければ、できなかったとする。</summary>
    [Fact]
    public async Task Handle_戻らず切り替わってもいなければできなかったとする()
    {
        var package = new FakePackage { HangAfterChange = true, IgnoreChange = true };

        var result = await CreateHandler(package).HandleAsync(new SetContextMenuEnabledCommand(true), default);

        result.Succeeded.Should().BeFalse();
    }

    /// <summary>パッケージの登録が戻らなくても、従来のメニューに出ていればできたとし、出る場所も知らせる。</summary>
    [Fact]
    public async Task Handle_戻らなくても従来のメニューに出ていればできたとする()
    {
        var package = new FakePackage { HangAfterChange = true, IgnoreChange = true, ClassicOnly = true, Hidden = true };

        var result = await CreateHandler(package).HandleAsync(new SetContextMenuEnabledCommand(true), default);

        result.Should().Be(new ContextMenuChangeResult(true, string.Empty, IsClassicOnly: true));
        package.Hidden.Should().BeFalse();
    }

    /// <summary>出る場所を調べられなくても、項目は出ているので、できたとする。</summary>
    /// <param name="registered">初めから登録しているかどうか。</param>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Handle_出る場所を調べられなくてもできたとする(bool registered)
    {
        var package = new FakePackage { Registered = registered, Hidden = true, FailsToFindPlace = true };

        var result = await CreateHandler(package).HandleAsync(new SetContextMenuEnabledCommand(true), default);

        result.Should().Be(new ContextMenuChangeResult(true, string.Empty));
        package.Hidden.Should().BeFalse();
    }

    /// <summary>パッケージの環境で動いているときは、切り替えない。</summary>
    [Fact]
    public async Task Handle_パッケージの環境では切り替えない()
    {
        var package = new FakePackage { Registered = true };

        var result = await CreateHandler(package, isPackaged: true).HandleAsync(new SetContextMenuEnabledCommand(false), default);

        result.Succeeded.Should().BeFalse();
        package.Hidden.Should().BeFalse();
    }

    /// <summary>外すときは、パッケージの登録は残して隠すだけにする。</summary>
    [Fact]
    public async Task Handle_外すときは登録を残して隠す()
    {
        var package = new FakePackage { Registered = true };

        var result = await CreateHandler(package).HandleAsync(new SetContextMenuEnabledCommand(false), default);

        result.Succeeded.Should().BeTrue();
        package.Registered.Should().BeTrue();
        package.Hidden.Should().BeTrue();
    }

    /// <summary>隠している間にアプリが更新されていれば、出すときに登録し直す。</summary>
    [Fact]
    public async Task Handle_登録が前の版のままなら登録し直す()
    {
        var package = new FakePackage { Registered = true, Hidden = true, Outdated = true };

        var result = await CreateHandler(package).HandleAsync(new SetContextMenuEnabledCommand(true), default);

        result.Succeeded.Should().BeTrue();
        package.RegisterCount.Should().Be(1);
        package.Hidden.Should().BeFalse();
    }

    /// <summary>登録済みなら、登録し直さずに隠すのをやめる。</summary>
    [Fact]
    public async Task Handle_登録済みなら登録し直さない()
    {
        var package = new FakePackage { Registered = true, Hidden = true };

        var result = await CreateHandler(package).HandleAsync(new SetContextMenuEnabledCommand(true), default);

        result.Succeeded.Should().BeTrue();
        package.Hidden.Should().BeFalse();
        package.RegisterCount.Should().Be(0);
    }

    /// <summary>登録していなければ、登録してから出す。</summary>
    [Fact]
    public async Task Handle_登録していなければ登録して出す()
    {
        var package = new FakePackage { Hidden = true };

        var result = await CreateHandler(package).HandleAsync(new SetContextMenuEnabledCommand(true), default);

        result.Succeeded.Should().BeTrue();
        package.Registered.Should().BeTrue();
        package.Hidden.Should().BeFalse();
        package.RegisterCount.Should().Be(1);
    }

    /// <summary>
    /// ハンドラーを作る。処理を戻さないパッケージでは、時間切れを早く確かめるため待つ長さを短くする。
    /// </summary>
    /// <param name="package">パッケージ。</param>
    /// <param name="isPackaged">パッケージの環境で動いているとするかどうか。</param>
    /// <returns>ハンドラー。</returns>
    private static SetContextMenuEnabledCommandHandler CreateHandler(FakePackage package, bool isPackaged = false) =>
        new(
            package,
            NullLogger<SetContextMenuEnabledCommandHandler>.Instance,
            package.HangAfterChange ? TimeSpan.FromMilliseconds(200) : TimeSpan.FromSeconds(10),
            () => isPackaged);

    /// <summary>
    /// Windows に触れないパッケージ。
    /// </summary>
    private sealed class FakePackage() : ContextMenuPackage(AppContext.BaseDirectory, new FakeDeployment(), Registry.CurrentUser)
    {
        /// <summary>登録しているかどうか。</summary>
        public bool Registered { get; set; }

        /// <summary>項目を隠しているかどうか。</summary>
        public bool Hidden { get; set; }

        /// <summary>登録が前の版のままかどうか。</summary>
        public bool Outdated { get; set; }

        /// <summary>従来のメニューだけに出ているかどうか。</summary>
        public bool ClassicOnly { get; set; }

        /// <summary>出る場所を調べるのを失敗させるかどうか。</summary>
        public bool FailsToFindPlace { get; init; }

        /// <summary>従来のメニューだけに出ているかを返す。</summary>
        public override bool IsClassicOnly() => FailsToFindPlace ? throw new InvalidOperationException() : ClassicOnly;

        /// <summary>登録の処理が始まるまで待ってから、項目を出せる登録があるかを返す。</summary>
        public override bool SettleRegistration()
        {
            _changed.Wait(TimeSpan.FromSeconds(30));
            return Registered || ClassicOnly;
        }

        /// <summary>登録した回数。</summary>
        public int RegisterCount { get; private set; }

        /// <summary>切り替えた後、処理を戻さないかどうか。</summary>
        public bool HangAfterChange { get; init; }

        /// <summary>切り替えを行わないかどうか。</summary>
        public bool IgnoreChange { get; init; }

        /// <summary>要るファイルはすべてあるとする。</summary>
        public override IReadOnlyList<string> FindMissingFiles() => [];

        /// <summary>登録の処理が始まった知らせ。</summary>
        private readonly ManualResetEventSlim _changed = new();

        /// <summary>登録しているかを返す。</summary>
        public override bool IsRegistered() => Registered;

        /// <summary>登録が前の版のままかを返す。</summary>
        public override bool IsOutdated() => Outdated;

        /// <summary>隠しているかを返す。</summary>
        public override bool IsHidden() => Hidden;

        /// <summary>隠すかどうかを決める。</summary>
        public override void SetHidden(bool hidden) => Hidden = hidden;

        /// <summary>登録したことにする。</summary>
        public override Task RegisterAsync(CancellationToken cancellationToken)
        {
            RegisterCount++;
            Outdated = false;
            return Change(true);
        }

        /// <summary>
        /// 登録の状態を変え、指定に応じて処理を戻さない。
        /// </summary>
        /// <param name="registered">変えた後の状態。</param>
        /// <returns>処理の完了。戻さないときは終わらない。</returns>
        private Task Change(bool registered)
        {
            if (!IgnoreChange)
                Registered = registered;
            _changed.Set();
            return HangAfterChange ? Task.Delay(Timeout.Infinite) : Task.CompletedTask;
        }
    }
}
