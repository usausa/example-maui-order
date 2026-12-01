namespace TableOrder.Server.Web.Components;

public sealed class AppPageBaseTests
{
    // 処理中に重ねた呼び出しは実行せず、終わるまで処理中にする
    [Fact]
    public async Task RunIgnoresCallWhileBusy()
    {
        // Arrange
        using var page = new TestPage();
        var source = new TaskCompletionSource();
        var calls = 0;
        var first = page.Run(() => source.Task);

        // Act
        await page.Run(() =>
        {
            calls++;
            return Task.CompletedTask;
        });
        var busy = page.RunBusy;
        var pageBusy = page.PageBusy;
        source.SetResult();
        await first;

        // Assert
        Assert.True(busy);
        Assert.True(pageBusy);
        Assert.Equal(0, calls);
        Assert.False(page.RunBusy);
        Assert.False(page.PageBusy);
    }

    // 例外で終わっても処理中を解除する
    [Fact]
    public async Task RunResetsBusyWhenActionThrows()
    {
        // Arrange
        using var page = new TestPage();

        // Act
        await Assert.ThrowsAsync<InvalidOperationException>(() => page.Run(static () => throw new InvalidOperationException()));

        // Assert
        Assert.False(page.RunBusy);
    }

    // 終えた直後に続けて届いた呼び出しは実行しない (二重押しの 2 回目)
    [Fact]
    public async Task RunIgnoresCallRightAfterFinished()
    {
        // Arrange
        using var page = new TestPage();
        var calls = 0;
        Task Action()
        {
            calls++;
            return Task.CompletedTask;
        }

        // Act
        await page.Run(Action);
        await page.Run(Action);

        // Assert
        Assert.Equal(1, calls);
    }

    // 読み込みの間は処理中にし、失敗は呼び出し元に返して処理中を解除する
    [Fact]
    public async Task LoadResetsBusyWhenFailed()
    {
        // Arrange
        using var page = new TestPage();
        var source = new TaskCompletionSource();
        var loading = page.Load(() => source.Task);
        var busy = page.PageBusy;

        // Act
        source.SetException(new InvalidOperationException());

        // Assert
        await Assert.ThrowsAsync<InvalidOperationException>(() => loading);
        Assert.True(busy);
        Assert.False(page.PageBusy);
    }

    // 書き込みの失敗は呼び出し元に返し、処理中を解除する
    [Fact]
    public async Task WriteResetsBusyWhenFailed()
    {
        // Arrange
        using var page = new TestPage();

        // Act
        await Assert.ThrowsAsync<InvalidOperationException>(() => page.Write(static () => throw new InvalidOperationException()));

        // Assert
        Assert.False(page.PageBusy);
    }

    // 画面を閉じたら読み込みの CancellationToken を取り消す
    [Fact]
    public void CancellationTokenIsCanceledWhenDisposed()
    {
        // Arrange
        using var page = new TestPage();
        var token = page.Token;

        // Act
        page.Dispose();

        // Assert
        Assert.True(token.IsCancellationRequested);
    }

    private sealed class TestPage : AppPageBase
    {
        public bool RunBusy => Busy;

        public bool PageBusy => IsBusy;

        public CancellationToken Token => CancellationToken;

        public Task Run(Func<Task> action) => RunAsync(action);

        public Task Load(Func<Task> load) => LoadAsync(load);

        public Task Write(Func<Task> operation) => WriteAsync(operation);
    }
}
