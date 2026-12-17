var builder = WebApplication.CreateBuilder(args);
var app = builder.Build();

Module[] modules =
[
    new("営業", "受発注管理", "注文と受注の進捗を確認"),
    new("営業", "取引先管理", "顧客と仕入先の情報を管理"),
    new("生産", "製造管理", "製造計画と工程を確認"),
    new("生産", "調達管理", "原材料の調達状況を確認"),
    new("生産", "物品管理", "資材と備品の在庫を管理"),
    new("人事", "社員管理", "社員の所属と連絡先を管理"),
    new("人事", "勤怠管理", "出退勤と勤務時間を確認"),
    new("システム", "アカウント管理", "利用者と権限を管理")
];

app.MapGet("/api/modules", () => modules);
app.Run();

record Module(string Category, string Name, string Description);
