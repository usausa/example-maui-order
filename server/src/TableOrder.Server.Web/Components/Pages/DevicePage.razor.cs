namespace TableOrder.Server.Web.Components.Pages;

using Microsoft.AspNetCore.Components;

using MudBlazor;

using TableOrder.Contract.Menu;
using TableOrder.Contract.Stores;
using TableOrder.Server.Web.Application.Context;

// 端末の管理 (選んだ店舗の端末の一覧、ペアリングコードと登録トークンの発行、登録トークンの取り消し、置き場所の割り当てと名前の変更、無効化)
public sealed partial class DevicePage
{
    private static readonly DeviceKind[] Kinds = [DeviceKind.Table, DeviceKind.Hall, DeviceKind.Kitchen, DeviceKind.Reception];

    private List<DeviceSummaryResult> devices = [];

    private List<TableListResponseItem> tables = [];

    private List<MenuResponseStation> stations = [];

    private string timeZone = string.Empty;

    private DeviceKind issueKind = DeviceKind.Table;

    private Guid? issueTableId;

    private IReadOnlyCollection<Guid> issueStationIds = [];

    private PairingCodeResult? issued;

    private List<DeviceEnrollmentEntity> tokens = [];

    private DeviceKind tokenKind = DeviceKind.Table;

    private int tokenMaxUses = 10;

    private int tokenDays = 7;

    private EnrollmentTokenResult? issuedToken;

    private DeviceSummaryResult? editing;

    private string editName = string.Empty;

    private Guid? editTableId;

    private IReadOnlyCollection<Guid> editStationIds = [];

    //--------------------------------------------------------------------------------
    // Property
    //--------------------------------------------------------------------------------

    [Inject]
    public required TimeProvider TimeProvider { get; set; }

    [Inject]
    public required NavigationManager Navigation { get; set; }

    [Inject]
    public required StoreSelection Selection { get; set; }

    [Inject]
    public required StoreService StoreService { get; set; }

    [Inject]
    public required DeviceService DeviceService { get; set; }

    [Inject]
    public required DeviceEnrollmentService EnrollmentService { get; set; }

    [Inject]
    public required IDialogService DialogService { get; set; }

    [Inject]
    public required ISnackbar Snackbar { get; set; }

    //--------------------------------------------------------------------------------
    // Lifecycle
    //--------------------------------------------------------------------------------

    protected override Task OnInitializedAsync()
    {
        Selection.Changed += OnSelectionChanged;
        return LoadAsync();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            Selection.Changed -= OnSelectionChanged;
        }

        base.Dispose(disposing);
    }

    // 店舗を選び直したら、出したコードとトークンと選んだ置き場所を消して読み直す (店舗の選択の操作の中から呼ばれるので、文脈を始め直す)
    private void OnSelectionChanged(object? sender, EventArgs e) =>
        _ = ReloadAsync(() =>
        {
            issued = null;
            issuedToken = null;
            SelectIssueKind(issueKind);
            return LoadAsync();
        });

    // 再読み込みすると変更の欄を閉じる (出したペアリングコードと登録トークンは、端末と EMM に入れ終えるまで出しておく)
    private Task LoadAsync() =>
        LoadAsync(async () =>
        {
            editing = null;
            if (Selection.StoreId is null)
            {
                devices = [];
                tables = [];
                stations = [];
                tokens = [];
                return;
            }

            timeZone = (await StoreService.GetStoreAsync(CancellationToken))?.TimeZone ?? string.Empty;
            devices = await DeviceService.GetSummaryListAsync(CancellationToken);
            tables = (await StoreService.GetTablesAsync(null, CancellationToken)).Value?.Items.ToList() ?? [];
            stations = await DeviceService.GetStationListAsync(CancellationToken);
            tokens = await EnrollmentService.GetTokenListAsync(CancellationToken);
        });

    //--------------------------------------------------------------------------------
    // Pairing code
    //--------------------------------------------------------------------------------

    private void SelectIssueKind(DeviceKind kind)
    {
        issueKind = kind;
        issueTableId = null;
        issueStationIds = [];
    }

    private Task IssueAsync() =>
        RunAsync(() => WriteAsync(async () =>
        {
            var result = await EnrollmentService.IssuePairingCodeAsync(
                issueKind,
                issueKind == DeviceKind.Table ? issueTableId : null,
                issueKind == DeviceKind.Kitchen ? issueStationIds.ToList() : [],
                CancellationToken.None);
            if (!result.Succeeded)
            {
                Snackbar.Add(ErrorMessage(result.Error), Severity.Error);
                return;
            }

            issued = result.Value;
        }));

    //--------------------------------------------------------------------------------
    // Enrollment token
    //--------------------------------------------------------------------------------

    private Task IssueTokenAsync() =>
        RunAsync(() => WriteAsync(async () =>
        {
            var result = await EnrollmentService.IssueEnrollmentTokenAsync(tokenKind, tokenMaxUses, tokenDays, CancellationToken.None);
            if (!result.Succeeded)
            {
                Snackbar.Add(ErrorMessage(result.Error), Severity.Error);
                return;
            }

            issuedToken = result.Value;
            tokens = await EnrollmentService.GetTokenListAsync(CancellationToken.None);
        }));

    // 取り消すと、それからの登録を断る (登録した端末はそのまま)。出したばかりのトークンなら、見せている値も消す
    private Task RevokeTokenAsync(DeviceEnrollmentEntity token) =>
        RunAsync(() => WriteAsync(async () =>
        {
            if (!await DialogService.ConfirmAsync(
                "登録トークンの取消",
                $"{FormatTime(token.CreatedAt)} に発行した{AdminNames.DeviceKindName(token.Kind)}の登録トークンを取り消しますか？ 登録済みの端末はそのまま使えます",
                "取消"))
            {
                return;
            }

            var error = await EnrollmentService.RevokeTokenAsync(token.Id, CancellationToken.None);
            if (error is not null)
            {
                Snackbar.Add(ErrorMessage(error), Severity.Error);
                return;
            }

            if (issuedToken?.Id == token.Id)
            {
                issuedToken = null;
            }

            Snackbar.Add("登録トークンを取り消しました", Severity.Success);
            tokens = await EnrollmentService.GetTokenListAsync(CancellationToken.None);
        }));

    //--------------------------------------------------------------------------------
    // Device
    //--------------------------------------------------------------------------------

    private void Edit(DeviceSummaryResult item)
    {
        editing = item;
        editName = item.Device.Name;
        editTableId = item.Device.TableId;
        editStationIds = item.StationIds;
    }

    private void CancelEdit() => editing = null;

    private Task SaveAsync() =>
        RunAsync(() => WriteAsync(async () =>
        {
            if (editing is not { } item)
            {
                return;
            }

            var error = await DeviceService.UpdateAsync(
                item.Device.Id,
                editName,
                item.Device.Kind == DeviceKind.Table ? editTableId : null,
                item.Device.Kind == DeviceKind.Kitchen ? editStationIds.ToList() : [],
                item.Device.Version,
                CancellationToken.None);
            if (error is not null)
            {
                Snackbar.Add(ErrorMessage(error), Severity.Error);
                return;
            }

            Snackbar.Add($"{editName.Trim()} を変更しました", Severity.Success);
            await LoadAsync();
        }));

    private Task RevokeAsync() =>
        RunAsync(() => WriteAsync(async () =>
        {
            if (editing is not { } item)
            {
                return;
            }

            if (!await DialogService.ConfirmAsync("端末の無効化", $"{item.Device.Name} を無効化しますか？ 端末の登録は解除されます", "無効化"))
            {
                return;
            }

            var error = await DeviceService.RevokeAsync(item.Device.Id, item.Device.Version, CancellationToken.None);
            if (error is not null)
            {
                Snackbar.Add(ErrorMessage(error), Severity.Error);
                return;
            }

            Snackbar.Add($"{item.Device.Name} を無効化しました", Severity.Success);
            await LoadAsync();
        }));

    //--------------------------------------------------------------------------------
    // Display
    //--------------------------------------------------------------------------------

    private string PlacementText(DeviceSummaryResult item) =>
        item.Device.Kind switch
        {
            DeviceKind.Table => item.Device.TableName is { } table ? $"テーブル {table}" : "未割り当て",
            DeviceKind.Kitchen => item.StationIds.Count > 0 ? String.Join("、", item.StationIds.Select(StationName)) : "未割り当て",
            _ => "--"
        };

    // 管理対象の構成の接続先 (この管理画面のサーバの URL)
    private string ApiEndPoint => Navigation.BaseUri;

    private bool IsUsable(DeviceEnrollmentEntity token) =>
        (token.RevokedAt is null) && (token.ExpiresAt > TimeProvider.GetUtcNow()) && (token.UsedCount < token.MaxUses);

    private string TokenStatusText(DeviceEnrollmentEntity token) =>
        token.RevokedAt is not null ? "取消済み" :
        token.ExpiresAt <= TimeProvider.GetUtcNow() ? "期限切れ" :
        token.UsedCount >= token.MaxUses ? "使用済み" :
        "利用可能";

    private string StationName(Guid id) =>
        stations.FirstOrDefault(x => x.Id == id)?.Name ?? id.ToString("D");

    private static string BatteryText(DeviceSummaryEntity device) =>
        device.BatteryLevel is { } level
            ? $"{Math.Round(level * 100, MidpointRounding.AwayFromZero)}%{(device.IsCharging == true ? " (充電中)" : string.Empty)}"
            : "--";

    // 店舗の現地の時刻で出す。最後の通信は、何年も前のことがあるので年から出す
    private string FormatTime(DateTimeOffset value) => AdminNames.FormatDateTime(value, timeZone);

    private string FormatLastSeen(DateTimeOffset value) => AdminNames.FormatFullDateTime(value, timeZone);

    private static string ErrorMessage(ServiceError error) =>
        AdminNames.ErrorMessage(error, static code => code == ErrorCodes.VersionMismatch ? "ほかで変更または無効化されたため、再読み込みしてください" : null);
}
