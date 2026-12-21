namespace DeviceVision.Api.Common;

public static class QueryPaging
{
    public static (int Page, int PageSize) Normalize(int page, int pageSize, int defaultSize = 20, int maxSize = 200)
    {
        if (page < 1) page = 1;
        if (pageSize < 1) pageSize = defaultSize;
        if (pageSize > maxSize) pageSize = maxSize;
        return (page, pageSize);
    }
}
