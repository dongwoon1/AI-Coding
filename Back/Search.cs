using Npgsql;
using System.Security.Claims;

internal static class Search
{
    public static void Map(RouteGroupBuilder api) => api.MapGet("/search",Find);

    private static async Task<IResult> Find(string? q, ClaimsPrincipal user, NpgsqlDataSource db, CancellationToken ct)
    {
        var term=q?.Trim();
        if(string.IsNullOrWhiteSpace(term) || term.Length>80 || term.Any(char.IsControl)) return Results.BadRequest();
        return await PortalDb.Rows(db,"""
            WITH matches AS (
                (SELECT 'partners' AS area,code,name FROM partners
                 WHERE portal_visible('partners',code) AND strpos(lower(code||' '||name),lower($1))>0
                 ORDER BY lower(code)=lower($1) DESC,code LIMIT 5)
                UNION ALL
                (SELECT 'items',code,name FROM items
                 WHERE portal_visible('items',code) AND strpos(lower(code||' '||name),lower($1))>0
                 ORDER BY lower(code)=lower($1) DESC,code LIMIT 5)
                UNION ALL
                (SELECT 'employees',code,name FROM employees
                 WHERE portal_visible('employees',code) AND department IS NOT NULL AND $2 AND strpos(lower(code||' '||name),lower($1))>0
                 ORDER BY lower(code)=lower($1) DESC,code LIMIT 5)
                UNION ALL
                (SELECT CASE o.kind WHEN 'sale' THEN 'orders' ELSE 'purchases' END,o.code,
                    p.name||' · '||to_char(o.ordered_on,'YYYY/MM/DD')
                 FROM orders o JOIN partners p ON p.code=o.partner
                 WHERE portal_visible('orders',o.code) AND strpos(lower(o.code||' '||p.name),lower($1))>0
                 ORDER BY lower(o.code)=lower($1) DESC,o.ordered_on DESC,o.code LIMIT 8)
                UNION ALL
                (SELECT 'production',j.code,i.name||coalesce(' · '||v.heat,'')
                 FROM production_jobs j JOIN items i ON i.code=j.product
                 LEFT JOIN LATERAL (SELECT heat FROM inspections WHERE job=j.code ORDER BY id DESC LIMIT 1) v ON true
                 WHERE portal_visible('production',j.code) AND strpos(lower(concat_ws(' ',j.code,j.order_code,i.name,v.heat)),lower($1))>0
                 ORDER BY lower(j.code)=lower($1) DESC,j.due_on DESC,j.code LIMIT 5)
            )
            SELECT area,code,name FROM matches
            ORDER BY lower(code)=lower($1) DESC,area,code
            """,ct,term,user.IsInRole("admin"));
    }
}
