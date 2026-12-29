namespace TableOrder.Server.Core.Accessors;

// テナントのわからない要求 (端末の登録、トークンの要求、決済の通知、電子レシート) で、テナントを決めるための行を引く
// すべてのテナントで一意の列で引き、引いた行のテナントをその後の処理の文脈にする (テナントの条件を調べるテストから外す)
// 1 件の取得は、なければ null
[DataAccessor]
[ExecuteConfig(typeof(DataProfile))]
public sealed partial class DirectoryAccessor
{
    [QueryFirstOrDefault]
    public partial ValueTask<DeviceEntity?> QueryDeviceAsync(Guid id, CancellationToken cancellationToken);

    // 登録で、同じ鍵の有効な端末を引く (登録し直した端末の前の登録を無効にする。店舗やテナントをまたいで登録し直すこともある)
    [Query]
    public partial ValueTask<List<DeviceEntity>> QueryActiveDeviceListByPublicKeyAsync(string publicKey, CancellationToken cancellationToken);

    [QueryFirstOrDefault]
    public partial ValueTask<DeviceEnrollmentEntity?> QueryEnrollmentByPairingCodeAsync(string pairingCode, CancellationToken cancellationToken);

    [QueryFirstOrDefault]
    public partial ValueTask<DeviceEnrollmentEntity?> QueryEnrollmentByTokenHashAsync(byte[] tokenHash, CancellationToken cancellationToken);

    // 決済サービスの結果の通知で、テナントのわからないまま取引番号で支払を引く
    [QueryFirstOrDefault]
    public partial ValueTask<PaymentEntity?> QueryPaymentByProviderReferenceAsync(string provider, string providerReference, CancellationToken cancellationToken);

    // 電子レシートの画面で、テナントのわからないままトークンで電子レシートを引く
    [QueryFirstOrDefault]
    public partial ValueTask<ReceiptEntity?> QueryReceiptByTokenAsync(string token, CancellationToken cancellationToken);
}
