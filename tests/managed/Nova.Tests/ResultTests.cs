// Nova.Tests – Result<T> and Error Handling Tests
using Nova.Core;
using Xunit;

namespace Nova.Tests;

public class ResultTests
{
    [Fact]
    public void Ok_ContainsValue_IsSuccess()
    {
        var result = Result<int>.Ok(42);
        Assert.True(result.IsSuccess);
        Assert.False(result.IsFailure);
        Assert.Equal(42, result.Value);
    }

    [Fact]
    public void Fail_ContainsError_ThrowsOnValue()
    {
        var result = Result<int>.Fail(NovaErrorCode.FileNotFound, "File missing");
        Assert.True(result.IsFailure);
        Assert.False(result.IsSuccess);
        Assert.Equal(NovaErrorCode.FileNotFound, result.Error.Code);
        Assert.Throws<InvalidOperationException>(() => _ = result.Value);
    }

    [Fact]
    public void Map_TransformsSuccessValue()
    {
        var result = Result<int>.Ok(21);
        var mapped = result.Map(x => x * 2);
        Assert.True(mapped.IsSuccess);
        Assert.Equal(42, mapped.Value);
    }

    [Fact]
    public void Map_PreservesFailure()
    {
        var result = Result<int>.Fail(NovaErrorCode.FileCorrupted, "Bad bytes");
        var mapped = result.Map(x => x.ToString());
        Assert.True(mapped.IsFailure);
        Assert.Equal(NovaErrorCode.FileCorrupted, mapped.Error.Code);
    }
}
