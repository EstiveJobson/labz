using Labz.Core.Project;
using Labz.Modules.Circuits.Model;
using Labz.Modules.Circuits.Project;

namespace Labz.Modules.Circuits.Tests;

internal static class Samples
{
    public static ProjectDocument Ref1Document()
    {
        var result = ProjectLoader.Load(File.ReadAllText(RepoPaths.Ref1Sample));
        Assert.Equal(ProjectLoadStatus.Success, result.Status);
        return result.Document!;
    }

    public static CircuitModel Ref1()
    {
        var mapped = CircuitProjectMapper.Map(Ref1Document());
        Assert.Empty(mapped.Problems);
        return mapped.Model!;
    }
}
