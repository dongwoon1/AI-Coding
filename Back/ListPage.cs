using System.Security.Claims;

internal static class ListPage
{
    // Zero requests the entire filtered list. No caller-provided values enter the SQL.
    public static bool TryRead(int? page,int? size,ClaimsPrincipal user,out int limit,out int offset)
    {
        limit=size ?? 10;
        offset=0;
        if (page is <1 or >1000000) return false;
        if (limit==0)
        {
            limit=int.MaxValue;
            return user.IsInRole("admin") && (page??1)==1;
        }
        if (limit is not (10 or 20 or 50)) return false;
        offset=((page??1)-1)*limit;
        return true;
    }
}
