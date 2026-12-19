using System.Globalization;
using System.Text;
using Npgsql;

internal static class Reports
{
    // Amounts represent ordered value, not revenue recognized or money collected.
    private const string Totals = """
        WITH orders_in_month AS (
          SELECT o.code,o.partner,o.kind,o.ordered_on,
            sum(l.quantity*l.unit_price) AS amount,
            sum((l.quantity-coalesce(m.moved,0))*l.unit_price) AS outstanding
          FROM orders o JOIN order_lines l ON l.order_code=o.code
          LEFT JOIN LATERAL (SELECT sum(abs(delta)) AS moved FROM stock_movements
              WHERE order_code=o.code AND line_no=l.line_no) m ON true
          WHERE portal_visible('orders',o.code) AND o.ordered_on>=$1 AND o.ordered_on<$2
            AND NOT EXISTS(SELECT FROM order_cancellations WHERE order_code=o.code)
          GROUP BY o.code
        )
        """;

    private const string Daily = """
        SELECT d::date AS day,
          count(o.code) FILTER (WHERE kind='sale') AS sales,
          count(o.code) FILTER (WHERE kind='purchase') AS purchases,
          coalesce(sum(amount) FILTER (WHERE kind='sale'),0)::text AS sold,
          coalesce(sum(amount) FILTER (WHERE kind='purchase'),0)::text AS bought,
          coalesce(sum(outstanding) FILTER (WHERE kind='sale'),0)::text AS unshipped,
          coalesce(sum(outstanding) FILTER (WHERE kind='purchase'),0)::text AS inbound
        FROM generate_series($1::date::timestamp,($2::date-1)::timestamp,interval '1 day') AS d
        LEFT JOIN orders_in_month o ON o.ordered_on=d::date
        GROUP BY d ORDER BY d
        """;

    private const string Partners = """
        SELECT p.code,p.name,count(*) AS orders,
          coalesce(sum(amount) FILTER (WHERE kind='sale'),0)::text AS sold,
          coalesce(sum(amount) FILTER (WHERE kind='purchase'),0)::text AS bought,
          coalesce(sum(outstanding) FILTER (WHERE kind='sale'),0)::text AS unshipped,
          coalesce(sum(outstanding) FILTER (WHERE kind='purchase'),0)::text AS inbound
        FROM orders_in_month o JOIN partners p ON p.code=o.partner
        GROUP BY p.code ORDER BY sum(amount) DESC,p.code
        """;

    public static void Map(RouteGroupBuilder api)
    {
        api.MapGet("/reports/{section}", Report).RequireAuthorization(p=>p.RequireRole("admin"));
    }

    private static async Task<IResult> Report(string section,string month,bool? csv,string? lang,NpgsqlDataSource db,CancellationToken ct)
    {
        if (!DateOnly.TryParseExact(month+"-01","yyyy-MM-dd",CultureInfo.InvariantCulture,
            DateTimeStyles.None,out var start) || start.Year is <1900 or >9998 ||
            section is not ("daily" or "partners")) return Results.BadRequest();
        var end=start.AddMonths(1);
        var sql=Totals+"\n"+(section=="daily"?Daily:Partners);
        if (csv!=true) return await PortalDb.Rows(db,sql,ct,start,end);
        await using var cmd=db.CreateCommand(sql);
        cmd.Parameters.AddWithValue(start);
        cmd.Parameters.AddWithValue(end);
        await using var reader=await cmd.ExecuteReaderAsync(ct);
        var output=new StringBuilder("\uFEFF");
        if (lang=="en")
        {
            output.Append(section=="daily"?"Date,Sales orders,Purchase orders":"Partner code,Partner name,Count");
            output.Append(",Sales (USD),Purchases (USD),Unshipped (USD),Unreceived (USD)\r\n");
        }
        else if (lang=="zh")
        {
            output.Append(section=="daily"?"日期,销售单数,采购单数":"往来单位编码,往来单位名称,笔数");
            output.Append(",销售额（USD）,采购额（USD）,未发货金额（USD）,未收货金额（USD）\r\n");
        }
        else if (lang=="ko")
        {
            output.Append(section=="daily"?"날짜,수주 건수,발주 건수":"거래처 코드,거래처명,건수");
            output.Append(",수주액 (USD),발주액 (USD),미출하액 (USD),미입고액 (USD)\r\n");
        }
        else
        {
            output.Append(section=="daily"?"日付,受注件数,発注件数":"取引先コード,取引先名,件数");
            output.Append(",受注額 (USD),発注額 (USD),未出荷額 (USD),未入荷額 (USD)\r\n");
        }
        while (await reader.ReadAsync(ct))
        {
            for(var i=0;i<reader.FieldCount;i++)
            {
                if (i>0) output.Append(',');
                var value=reader.GetValue(i);
                var text=value is DateOnly date?date.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture):
                    Convert.ToString(value,CultureInfo.InvariantCulture)??"";
                if (section=="partners" && i<2 && text.TrimStart().FirstOrDefault() is '=' or '+' or '-' or '@')
                    text="'"+text;
                output.Append('"').Append(text.Replace("\"","\"\"")).Append('"');
            }
            output.Append("\r\n");
        }
        return Results.File(Encoding.UTF8.GetBytes(output.ToString()),"text/csv; charset=utf-8",$"{section}-{month}.csv");
    }
}
