namespace TableOrder.Server.Web.Components.Pages;

using Microsoft.AspNetCore.Components;

using MudBlazor;

using TableOrder.Server.Web.Application.Context;

// チェーンの設定 (選んだテナントの名前・ロゴ・色)。保存すると、テナントのすべての店舗のテーブル端末に知らせる
public sealed partial class BrandPage
{
    private static readonly (string Name, IReadOnlyList<string> Roles)[] Groups =
    [
        ("Brand (主色・補助色)", ThemeRoles.Brand),
        ("Neutral (背景・面・文字・罫線)", ThemeRoles.Neutral),
        ("Status (エラー・完了・注意)", ThemeRoles.Status)
    ];

    private readonly Dictionary<string, string?> colors = ThemeRoles.All.ToDictionary(static x => x, static _ => (string?)null);

    private List<string> images = [];

    private int? version;

    private string nameJa = string.Empty;

    private string? nameEn;

    private string? logo;

    private string? logoPreview;

    //--------------------------------------------------------------------------------
    // Property
    //--------------------------------------------------------------------------------

    [Inject]
    public required StoreSelection Selection { get; set; }

    [Inject]
    public required SettingsService SettingsService { get; set; }

    [Inject]
    public required ImageService ImageService { get; set; }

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

    // テナントを選び直したら読み直す (店舗の選択の操作の中から呼ばれるので、文脈を始め直す)
    private void OnSelectionChanged(object? sender, EventArgs e) =>
        _ = ReloadAsync(LoadAsync);

    private Task LoadAsync() =>
        LoadAsync(async () =>
        {
            version = null;
            if (Selection.TenantId is null)
            {
                return;
            }

            if (await SettingsService.GetBrandAsync(CancellationToken) is not { } brand)
            {
                return;
            }

            images = (await ImageService.GetNamesAsync(CancellationToken)).ToList();
            nameJa = brand.Name.Ja;
            nameEn = brand.Name.En;
            foreach (var role in ThemeRoles.All)
            {
                colors[role] = brand.Theme.GetValueOrDefault(role);
            }

            version = brand.Version;
            await ShowLogoAsync(brand.LogoImageName);
        });

    //--------------------------------------------------------------------------------
    // Edit
    //--------------------------------------------------------------------------------

    private Task SelectLogoAsync(string? name) => LoadAsync(() => ShowLogoAsync(name));

    // 選んだロゴを小さく見せる (画像は小さいので、ページに埋めて出す)
    private async Task ShowLogoAsync(string? name)
    {
        logo = name;
        logoPreview = null;
        if ((name is not null) && (await ImageService.GetAsync(name, CancellationToken) is { Succeeded: true } image))
        {
            logoPreview = $"data:{image.Value.ContentType};base64,{Convert.ToBase64String(image.Value.Content.Span)}";
        }
    }

    private Task SaveAsync() =>
        RunAsync(() => WriteAsync(async () =>
        {
            if (version is not { } current)
            {
                return;
            }

            var theme = colors
                .Where(static x => !String.IsNullOrWhiteSpace(x.Value))
                .ToDictionary(static x => x.Key, static x => x.Value!.Trim());
            var name = new LocalizedText { Ja = nameJa.Trim(), En = String.IsNullOrWhiteSpace(nameEn) ? null : nameEn.Trim() };
            var result = await SettingsService.UpdateBrandAsync(new BrandSettings(name, logo, theme, current), CancellationToken.None);
            if (!result.Succeeded)
            {
                Snackbar.Add(AdminNames.ErrorMessage(result.Error), Severity.Error);
                return;
            }

            // 知らせられなかった店舗は、読み直した版でもう一度保存すると知らせ直す
            if (result.Value.UnnotifiedStores.Count > 0)
            {
                Snackbar.Add($"チェーンの設定を保存しましたが、{String.Join("、", result.Value.UnnotifiedStores.Select(static x => x.Ja))} の端末に通知できませんでした (もう一度保存してください)", Severity.Warning);
            }
            else
            {
                Snackbar.Add("チェーンの設定を保存しました", Severity.Success);
            }

            await LoadAsync();
        }));

    //--------------------------------------------------------------------------------
    // Display
    //--------------------------------------------------------------------------------

    // 入れた色の見本 (形の違う色は見本を出さない)
    private string SwatchStyle(string role) =>
        ThemeRoles.IsColor(colors[role]) ? $"background-color: {ToCss(colors[role]!)}" : "background-color: transparent";

    // #AARRGGBB は CSS では #RRGGBBAA にする
    private static string ToCss(string color) =>
        color.Length == 9 ? "#" + color[3..] + color[1..3] : color;
}
