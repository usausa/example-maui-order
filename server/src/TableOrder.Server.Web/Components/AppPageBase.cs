namespace TableOrder.Server.Web.Components;

using Microsoft.AspNetCore.Components;

using TableOrder.Server.Web.Application.Context;

// 画面のイベントと引数の受け取りの間は、業務の処理のコンテキストを始めておく
public abstract class AppPageBase : ComponentBase, IHandleEvent, IDisposable
{
    // 続けて押した (ダブルクリック) とみなす間隔。処理がすぐに終わる (待ちのない書き込み) と、2 回目の押下は終わったあとに届く
    private const long RepeatMilliseconds = 1000;

    private CancellationTokenSource? cancellation;

    // 前の処理を終えた時刻 (Environment.TickCount64)
    private long? completedAt;

    [Inject]
    private BlazorServiceScope ServiceScope { get; set; } = default!;

    // 押したボタンの処理を待っている間 (ボタンを押せなくし、重ねて押した処理を断る。二重押しで 2 回発行しない)
    protected bool Busy { get; private set; }

    protected bool IsLoading { get; private set; }

    protected bool IsRunning { get; private set; }

    // 読み込み、書き込み、押したボタンの処理のどれかの間 (書き込みのボタンを押せなくする)
    protected bool IsBusy => IsLoading || IsRunning || Busy;

    // 画面を閉じたら (回線が切れたら) 読み込みを止める。書き込みには渡さない (途中で止めない)
    protected CancellationToken CancellationToken => (cancellation ??= new CancellationTokenSource()).Token;

    Task IHandleEvent.HandleEventAsync(EventCallbackWorkItem item, object? arg) => HandleEventAsync(item, arg);

    protected async Task HandleEventAsync(EventCallbackWorkItem callback, object? arg)
    {
        using var scope = ServiceScope.Begin();

        var task = callback.InvokeAsync(arg);
        var shouldAwait = task.Status != TaskStatus.RanToCompletion && task.Status != TaskStatus.Canceled;
        StateHasChanged();
        if (shouldAwait)
        {
            try
            {
                await task;
            }
            catch
            {
                if (task.IsCanceled)
                {
                    return;
                }

                throw;
            }

            StateHasChanged();
        }
    }

    public override async Task SetParametersAsync(ParameterView parameters)
    {
        using var scope = ServiceScope.Begin();
        await base.SetParametersAsync(parameters);
    }

    public void Dispose()
    {
        Dispose(true);
        GC.SuppressFinalize(this);
    }

    protected virtual void Dispose(bool disposing)
    {
        if (disposing && (cancellation is not null))
        {
            cancellation.Cancel();
            cancellation.Dispose();
            cancellation = null;
        }
    }

    // 画面のイベントの外 (ほかの部品からの通知) で業務の処理を呼ぶときに、コンテキストを始める
    protected IDisposable BeginServiceScope() => ServiceScope.Begin();

    // ほかの部品の通知 (店舗の選び直し、店舗の通知) で再読み込みする。画面のスレッドでコンテキストを始めて行い、
    // 失敗は画面の ErrorBoundary に渡す (通知の中の例外は待つ人がいないので、渡さないと捨てられる)
    protected Task ReloadAsync(Func<Task> reload) =>
        InvokeAsync(async () =>
        {
            try
            {
                using (BeginServiceScope())
                {
                    await reload();
                }

                StateHasChanged();
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                await DispatchExceptionAsync(ex);
            }
        });

    // 発行や追加のように、重ねて押すと 2 回行う処理を 1 回だけ行う (処理中は Busy でボタンを押せなくし、終えた直後に続けて届いた押下も断る)
    protected async Task RunAsync(Func<Task> action)
    {
        if (Busy || ((completedAt is { } at) && (Environment.TickCount64 - at < RepeatMilliseconds)))
        {
            return;
        }

        Busy = true;
        try
        {
            await action();
        }
        finally
        {
            Busy = false;
            completedAt = Environment.TickCount64;
        }
    }

    // 読み込みの間は IsLoading にする (失敗は画面の ErrorBoundary に渡る)
    protected async Task LoadAsync(Func<Task> load)
    {
        IsLoading = true;
        try
        {
            await load();
        }
        finally
        {
            IsLoading = false;
        }
    }

    // 書き込みの間は IsRunning にする (書き込めたあとの再読み込みは操作の中で行う。失敗は画面の ErrorBoundary に渡る)
    protected async Task WriteAsync(Func<Task> operation)
    {
        IsRunning = true;
        try
        {
            await operation();
        }
        finally
        {
            IsRunning = false;
        }
    }
}
