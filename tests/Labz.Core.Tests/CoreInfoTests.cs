using Labz.Core;

namespace Labz.Core.Tests;

public class CoreInfoTests
{
    [Fact]
    public void Version_is_semantic_without_build_metadata()
    {
        Assert.Matches(@"^\d+\.\d+\.\d+(-[0-9A-Za-z.-]+)?$", CoreInfo.Version);
    }
}
