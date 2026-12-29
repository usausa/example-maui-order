namespace TableOrder.Server.Web.Endpoints;

using Microsoft.Extensions.DependencyInjection;

using TableOrder.Contract.Bills;
using TableOrder.Contract.Payments;
using TableOrder.Contract.Visits;
using TableOrder.Server.Core.Accessors;
using TableOrder.Server.Core.Services;

public sealed class PaymentEndpointsTests : IClassFixture<ServerFactory>
{
    private readonly ServerFactory factory;

    public PaymentEndpointsTests(ServerFactory factory)
    {
        this.factory = factory;
    }

    // QR コード決済は決済サービスの通知で払い終え、残りがなくなると来店を閉じて電子レシートを出す
    [Fact]
    public async Task QrPaymentCompletesByCallbackAndClosesVisit()
    {
        // Arrange
        var store = await factory.CreateStoreAsync();
        using var table = await SignInAsync(store.TableCodes[0]);
        using var hall = await SignInAsync(store.HallCode);
        var (visit, bill) = await CheckoutAsync(store, table);

        // Act / Assert: 残りを超える額は受けない
        using var over = await table.PostAsync($"{ApiRoutes.Visits}/{visit.Id}/payments", new PaymentCreateRequest { Id = Guid.CreateVersion7(), Method = PaymentMethod.QrCode, Amount = bill.Total + 1 });
        Assert.Equal("PAYMENT_AMOUNT_INVALID", await TestDevice.ReadErrorCodeAsync(over));

        // Act / Assert: QR を出す
        var id = Guid.CreateVersion7();
        using var created = await table.PostAsync($"{ApiRoutes.Visits}/{visit.Id}/payments", new PaymentCreateRequest { Id = id, Method = PaymentMethod.QrCode, Amount = bill.Total });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var payment = await TestDevice.ReadAsync<PaymentResponse>(created);
        Assert.Equal(PaymentStatus.Pending, payment.Status);
        Assert.NotNull(payment.QrCode);
        Assert.NotNull(payment.ExpiresAt);

        // Act / Assert: 決済サービスの通知 (匿名) で払い終える
        using var anonymous = factory.CreateClient();
        using var callback = await anonymous.PostAsJsonAsync($"{ApiRoutes.Payments}/callbacks/fake", new PaymentCallbackRequest { ProviderReference = id.ToString("N"), Status = PaymentStatus.Completed }, TestDevice.JsonOptions, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.NoContent, callback.StatusCode);
        Assert.Equal(PaymentStatus.Completed, (await table.GetAsync<PaymentResponse>($"{ApiRoutes.Payments}/{id}")).Status);
        var closed = await hall.GetAsync<VisitResponse>($"{ApiRoutes.Visits}/{visit.Id}");
        Assert.Equal(VisitStatus.Closed, closed.Status);
        Assert.Equal(VisitClosedBy.TablePayment, closed.ClosedBy);
        var receipt = await table.GetAsync<ReceiptResponse>($"{ApiRoutes.Visits}/{visit.Id}/receipt");
        Assert.Contains($"{ApiRoutes.Receipts}/", receipt.Url.AbsolutePath, StringComparison.Ordinal);
        Assert.Equal(bill.Total, receipt.Total);
    }

    // 割り勘はカードで何回かに分けて払い、残りがなくなったら来店を閉じる
    [Fact]
    public async Task SplitCardPaymentsCloseVisit()
    {
        // Arrange
        var store = await factory.CreateStoreAsync();
        using var table = await SignInAsync(store.TableCodes[0]);
        var (visit, bill) = await CheckoutAsync(store, table);
        var half = bill.SplitAmounts[0];

        // Act / Assert: 1 人目
        var first = await PayByCardAsync(table, visit, half);
        Assert.Equal(PaymentStatus.Completed, first.Status);
        Assert.Equal(VisitStatus.Paying, (await table.GetAsync<VisitResponse>($"{ApiRoutes.Devices}/me/visit")).Status);

        // Act / Assert: 2 人目で閉じる
        await PayByCardAsync(table, visit, bill.Total - half);
        using var current = await table.Client.GetAsync(new Uri($"{ApiRoutes.Devices}/me/visit", UriKind.Relative), TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.NoContent, current.StatusCode);
    }

    // 待っている支払をやめると、その額をまた払える。会計をやめると待っている支払もやめる
    [Fact]
    public async Task CancelReleasesPendingAmount()
    {
        // Arrange
        var store = await factory.CreateStoreAsync();
        using var table = await SignInAsync(store.TableCodes[0]);
        var (visit, bill) = await CheckoutAsync(store, table);
        var first = await CreateQrAsync(table, visit, bill.Total);

        // Act / Assert: 待っている分は払えない
        using var blocked = await table.PostAsync($"{ApiRoutes.Visits}/{visit.Id}/payments", new PaymentCreateRequest { Id = Guid.CreateVersion7(), Method = PaymentMethod.QrCode, Amount = bill.Total });
        Assert.Equal("PAYMENT_AMOUNT_INVALID", await TestDevice.ReadErrorCodeAsync(blocked));

        // Act / Assert: やめると払える
        using var cancelled = await table.PostAsync($"{ApiRoutes.Payments}/{first.Id}/cancel", new { });
        Assert.Equal(PaymentStatus.Cancelled, (await TestDevice.ReadAsync<PaymentResponse>(cancelled)).Status);
        var second = await CreateQrAsync(table, visit, bill.Total);

        // Act / Assert: 会計をやめると待っている支払もやめる
        using var reopened = await table.Client.PostAsync(new Uri($"{ApiRoutes.Visits}/{visit.Id}/checkout/cancel", UriKind.Relative), null, TestContext.Current.CancellationToken);
        Assert.Equal(VisitStatus.Open, (await TestDevice.ReadAsync<VisitResponse>(reopened)).Status);
        Assert.Equal(PaymentStatus.Cancelled, (await table.GetAsync<PaymentResponse>($"{ApiRoutes.Payments}/{second.Id}")).Status);
    }

    // 会計中の来店をレジで閉じると待っている支払をやめ、あとで届いた結果では払い終えない (二重に払わせない)
    [Fact]
    public async Task RegisterCloseCancelsPendingPayment()
    {
        // Arrange
        var store = await factory.CreateStoreAsync();
        using var table = await SignInAsync(store.TableCodes[0]);
        using var hall = await SignInAsync(store.HallCode);
        var (visit, bill) = await CheckoutAsync(store, table);
        var pending = await CreateQrAsync(table, visit, bill.Total);

        // Act
        using var closed = await hall.PostAsync($"{ApiRoutes.Visits}/{visit.Id}/close", new VisitCloseRequest { ClosedBy = VisitClosedBy.Register, Version = visit.Version });
        using var anonymous = factory.CreateClient();
        using var callback = await anonymous.PostAsJsonAsync($"{ApiRoutes.Payments}/callbacks/fake", new PaymentCallbackRequest { ProviderReference = pending.Id.ToString("N"), Status = PaymentStatus.Completed }, TestDevice.JsonOptions, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(VisitClosedBy.Register, (await TestDevice.ReadAsync<VisitResponse>(closed)).ClosedBy);
        Assert.Equal(PaymentStatus.Cancelled, (await table.GetAsync<PaymentResponse>($"{ApiRoutes.Payments}/{pending.Id}")).Status);
    }

    // 店舗の設定で電子レシートを外した店は、テーブルで払い終えても電子レシートを作らない
    [Fact]
    public async Task NoReceiptWhenStoreTurnsItOff()
    {
        // Arrange
        var store = await factory.CreateStoreAsync();
        using var table = await SignInAsync(store.TableCodes[0]);
        using (factory.BeginStore(store))
        {
            var service = factory.Services.GetRequiredService<SettingsService>();
            var settings = (await service.GetStoreSettingsAsync(TestContext.Current.CancellationToken))!;
            Assert.True(settings.ElectronicReceipt);
            Assert.Null(await service.UpdateStoreSettingsAsync(settings with { ElectronicReceipt = false }, null, TestContext.Current.CancellationToken));
        }

        var (visit, bill) = await CheckoutAsync(store, table);

        // Act
        var paid = await PayByCardAsync(table, visit, bill.Total);

        // Assert
        Assert.Equal(PaymentStatus.Completed, paid.Status);
        using var receipt = await table.Client.GetAsync(new Uri($"{ApiRoutes.Visits}/{visit.Id}/receipt", UriKind.Relative), TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.NotFound, receipt.StatusCode);
        Assert.Equal("NOT_FOUND", await TestDevice.ReadErrorCodeAsync(receipt));
    }

    // 会計を始める前は払えない
    [Fact]
    public async Task PaymentRequiresCheckout()
    {
        // Arrange
        var store = await factory.CreateStoreAsync();
        using var table = await SignInAsync(store.TableCodes[0]);
        var visit = await factory.OpenVisitAsync(store, 0, adults: 1);

        // Act
        using var response = await table.PostAsync($"{ApiRoutes.Visits}/{visit.Id}/payments", new PaymentCreateRequest { Id = Guid.CreateVersion7(), Method = PaymentMethod.QrCode, Amount = 100 });

        // Assert
        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.Equal("VISIT_NOT_OPEN", await TestDevice.ReadErrorCodeAsync(response));
    }

    // テーブルの決済端末の結果は、失敗したときも払い終えたときも、決済サービスと取引番号を支払に残す
    [Fact]
    public async Task CardResultSavesProviderReference()
    {
        // Arrange
        var store = await factory.CreateStoreAsync();
        using var table = await SignInAsync(store.TableCodes[0]);
        var (visit, bill) = await CheckoutAsync(store, table);
        var directory = factory.Services.GetRequiredService<DirectoryAccessor>();
        var declinedReference = Guid.CreateVersion7().ToString("N");
        var paidReference = Guid.CreateVersion7().ToString("N");

        // Act
        var declined = await SendCardResultAsync(table, visit, bill.Total, PaymentStatus.Failed, declinedReference);
        var paid = await SendCardResultAsync(table, visit, bill.Total, PaymentStatus.Completed, paidReference);

        // Assert
        Assert.Equal(PaymentStatus.Failed, declined.Status);
        Assert.Equal(PaymentStatus.Completed, paid.Status);
        Assert.Equal(declined.Id, (await directory.QueryPaymentByProviderReferenceAsync("card", declinedReference, TestContext.Current.CancellationToken))?.Id);
        Assert.Equal(paid.Id, (await directory.QueryPaymentByProviderReferenceAsync("card", paidReference, TestContext.Current.CancellationToken))?.Id);
    }

    // 決済サービスの通知で結果を受けたあとも取引番号で支払を引けるので、重ねて届いた通知も受ける (結果は最初のまま)
    [Fact]
    public async Task RepeatedCallbackKeepsFirstResult()
    {
        // Arrange
        var store = await factory.CreateStoreAsync();
        using var table = await SignInAsync(store.TableCodes[0]);
        var (visit, bill) = await CheckoutAsync(store, table);
        using var anonymous = factory.CreateClient();

        // Act / Assert: 失敗の通知のあとに届いた通知も受け、失敗のままにする
        var declined = await CreateQrAsync(table, visit, bill.Total);
        using var failed = await PostCallbackAsync(anonymous, declined.Id, PaymentStatus.Failed);
        using var failedAgain = await PostCallbackAsync(anonymous, declined.Id, PaymentStatus.Completed);
        Assert.Equal(HttpStatusCode.NoContent, failed.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, failedAgain.StatusCode);
        Assert.Equal(PaymentStatus.Failed, (await table.GetAsync<PaymentResponse>($"{ApiRoutes.Payments}/{declined.Id}")).Status);

        // Act / Assert: 払い終えた通知のあとに届いた通知も受け、払い終えたままにする
        var paid = await CreateQrAsync(table, visit, bill.Total);
        using var completed = await PostCallbackAsync(anonymous, paid.Id, PaymentStatus.Completed);
        using var completedAgain = await PostCallbackAsync(anonymous, paid.Id, PaymentStatus.Failed);
        Assert.Equal(HttpStatusCode.NoContent, completed.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, completedAgain.StatusCode);
        Assert.Equal(PaymentStatus.Completed, (await table.GetAsync<PaymentResponse>($"{ApiRoutes.Payments}/{paid.Id}")).Status);
    }

    private static Task<HttpResponseMessage> PostCallbackAsync(HttpClient client, Guid id, PaymentStatus status) =>
        client.PostAsJsonAsync($"{ApiRoutes.Payments}/callbacks/fake", new PaymentCallbackRequest { ProviderReference = id.ToString("N"), Status = status }, TestDevice.JsonOptions, TestContext.Current.CancellationToken);

    private async Task<TestDevice> SignInAsync(string code)
    {
        var device = new TestDevice(factory.CreateClient());
        await device.SignInAsync(code);
        return device;
    }

    // 2 人で来店してサラダを頼み、会計を始める
    private async Task<(VisitResponse Visit, BillResponse Bill)> CheckoutAsync(TestStore store, TestDevice table)
    {
        var visit = await factory.OpenVisitAsync(store, 0);
        var menu = await TestMenu.LoadAsync(table);
        using var ordered = await table.PostAsync($"{ApiRoutes.Visits}/{visit.Id}/orders", menu.Order(menu.Line(TestMenu.Salad, 3)));
        ordered.EnsureSuccessStatusCode();
        var bill = await table.GetAsync<BillResponse>($"{ApiRoutes.Visits}/{visit.Id}/bill");
        using var checkout = await table.PostAsync($"{ApiRoutes.Visits}/{visit.Id}/checkout", new CheckoutRequest { BillVersion = bill.BillVersion, Version = visit.Version });
        return (await TestDevice.ReadAsync<VisitResponse>(checkout), bill);
    }

    private static async Task<PaymentResponse> CreateQrAsync(TestDevice table, VisitResponse visit, decimal amount)
    {
        using var response = await table.PostAsync($"{ApiRoutes.Visits}/{visit.Id}/payments", new PaymentCreateRequest { Id = Guid.CreateVersion7(), Method = PaymentMethod.QrCode, Amount = amount });
        return await TestDevice.ReadAsync<PaymentResponse>(response);
    }

    // テーブルの決済端末で払う
    private static Task<PaymentResponse> PayByCardAsync(TestDevice table, VisitResponse visit, decimal amount) =>
        SendCardResultAsync(table, visit, amount, PaymentStatus.Completed, Guid.CreateVersion7().ToString("N"));

    private static async Task<PaymentResponse> SendCardResultAsync(TestDevice table, VisitResponse visit, decimal amount, PaymentStatus status, string reference)
    {
        using var created = await table.PostAsync($"{ApiRoutes.Visits}/{visit.Id}/payments", new PaymentCreateRequest { Id = Guid.CreateVersion7(), Method = PaymentMethod.CreditCard, Amount = amount });
        var payment = await TestDevice.ReadAsync<PaymentResponse>(created);
        using var result = await table.PostAsync($"{ApiRoutes.Payments}/{payment.Id}/result", new PaymentResultRequest { Status = status, Provider = "card", ProviderReference = reference });
        return await TestDevice.ReadAsync<PaymentResponse>(result);
    }
}
