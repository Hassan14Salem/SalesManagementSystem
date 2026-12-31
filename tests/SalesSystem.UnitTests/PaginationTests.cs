using SalesSystem.Application.Common;
using SalesSystem.Contracts.Common;
using Xunit;

namespace SalesSystem.UnitTests;

public sealed class PaginationTests
{
    [Theory]
    [InlineData(0, 0, 1, 20)]
    [InlineData(-5, 10, 1, 10)]
    [InlineData(2, 150, 2, 100)]
    [InlineData(3, 50, 3, 50)]
    public void Normalize_ClampsInvalidPageNumberAndPageSize(
        int inputPage, int inputSize, int expectedPage, int expectedSize)
    {
        var req = new PagedRequest { PageNumber = inputPage, PageSize = inputSize };
        var (page, size) = PaginationExtensions.Normalize(req);

        Assert.Equal(expectedPage, page);
        Assert.Equal(expectedSize, size);
    }

    [Fact]
    public void PagedResult_ComputesNavigationMetadataAccurately()
    {
        var result = new PagedResult<int>([1, 2], TotalCount: 45, PageNumber: 2, PageSize: 20);

        Assert.Equal(3, result.TotalPages);
        Assert.True(result.HasPreviousPage);
        Assert.True(result.HasNextPage);
    }
}
