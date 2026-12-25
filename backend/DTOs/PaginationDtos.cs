namespace WarehouseDebt.Api.DTOs;

public record PagedResult<T>(
    IReadOnlyList<T> Items,
    int TotalCount,
    int Page,
    int PageSize
);

public static class PaginationHelper
{
    public const int DefaultPage = 1;
    public const int DefaultPageSize = 20;
    public const int MaxPageSize = 100;

    public static (int Page, int PageSize) Normalize(int? page, int? pageSize)
    {
        var normalizedPage = page.HasValue && page.Value > 0 ? page.Value : DefaultPage;
        var normalizedPageSize = pageSize.HasValue && pageSize.Value > 0
            ? Math.Min(pageSize.Value, MaxPageSize)
            : DefaultPageSize;
        return (normalizedPage, normalizedPageSize);
    }
}
