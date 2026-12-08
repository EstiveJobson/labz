using Labz.Core.Project;
using Labz.Modules.Circuits.Assistant;
using Labz.Modules.Circuits.Editing;

namespace Labz.Modules.Circuits.Tests.Assistant;

// AI-7 (core): an accepted proposal is one undo step, all or nothing, and leaves a history entry with source grok.
public class AcceptProposalTests
{
    private static readonly DateTimeOffset At = new(2026, 12, 7, 10, 0, 0, TimeSpan.FromHours(-3));

    [Fact]
    public void Apply_params_is_one_undo_step()
    {
        var editor = new CircuitEditor(Samples.Ref1Document());
        var scope = editor.ApplyParams([("R1", "resistance", "180 Ω"), ("R2", "resistance", "180 Ω"), ("S1", "state", "closed")]);
        Assert.Equal(["R1", "R2", "S1"], scope.Components.Order());
        Assert.Equal("180 Ω", Param(editor, "R1", "resistance"));
        Assert.Equal("closed", Param(editor, "S1", "state"));
        Assert.True(editor.IsDirty);

        editor.Undo();
        Assert.Equal("150 Ω", Param(editor, "R1", "resistance"));
        Assert.Equal("150 Ω", Param(editor, "R2", "resistance"));
        Assert.Equal("open", Param(editor, "S1", "state"));
        Assert.False(editor.CanUndo);
    }

    [Fact]
    public void Apply_params_with_one_bad_value_changes_nothing()
    {
        var editor = new CircuitEditor(Samples.Ref1Document());
        var before = ProjectLoader.Save(editor.Project);
        var version = editor.Version;
        Assert.Throws<EditException>(() => editor.ApplyParams([("R1", "resistance", "180 Ω"), ("R2", "resistance", "180 V")]));
        Assert.Throws<EditException>(() => editor.ApplyParams([("R1", "resistance", "180 Ω"), ("R99", "resistance", "1 kΩ")]));
        Assert.Equal(before, ProjectLoader.Save(editor.Project));
        Assert.Equal(version, editor.Version);
        Assert.False(editor.CanUndo);
    }

    [Fact]
    public void Apply_params_with_nothing_new_records_no_step()
    {
        var editor = new CircuitEditor(Samples.Ref1Document());
        editor.ApplyParams([("R1", "resistance", "150 Ω")]);
        Assert.False(editor.CanUndo);
        Assert.False(editor.IsDirty);
    }

    [Fact]
    public void Accepted_changes_are_history_with_source_grok_and_survive_save_and_open()
    {
        var project = Samples.Ref1Document();
        var proposal = ChangeProposalReader.Read(
            File.ReadAllText(Path.Combine(ProposalReaderTests.ChangeFixtures, "valid", "r1-to-180.json")),
            project.Modules.Circuits).Proposal!;
        var editor = new CircuitEditor(project);
        editor.ApplyParams([.. proposal.Changes.Select(change => (change.ComponentId, change.Parameter, change.To))]);
        AssistantHistory.RecordChanges(project, proposal.Changes, At);

        var entry = Assert.Single(project.History);
        Assert.Equal("grok", entry.Source);
        Assert.Equal("R1.resistance: 150 Ω → 180 Ω", entry.Change);

        var reopened = ProjectLoader.Load(ProjectLoader.Save(project));
        Assert.Equal(ProjectLoadStatus.Success, reopened.Status);
        var saved = Assert.Single(reopened.Document!.History);
        Assert.Equal(("grok", entry.Change, At), (saved.Source, saved.Change, saved.At));
    }

    [Fact]
    public void An_accepted_idea_is_a_new_laid_out_project_with_a_grok_entry()
    {
        var proposal = CircuitProposalReader.Read(
            File.ReadAllText(Path.Combine(ProposalReaderTests.CircuitFixtures, "valid", "rc-filter.json"))).Proposal!;
        var project = AssistantHistory.NewProject(proposal, "um filtro RC", "Filtro RC", "id-1", At);
        Assert.Equal("um filtro RC", project.Idea);
        Assert.Equal("grok", Assert.Single(project.History).Source);
        Assert.Contains(project.Modules.Circuits.Components, component => component.Layout.Rotation == 90);
        Assert.All(proposal.Circuit.Components, component => Assert.Equal(0, component.Layout.X));

        var reopened = ProjectLoader.Load(ProjectLoader.Save(project));
        Assert.Equal(ProjectLoadStatus.Success, reopened.Status);
        Assert.True(new CircuitsModule().Calculate(reopened.Document!).Succeeded);
    }

    private static string Param(CircuitEditor editor, string id, string name) =>
        editor.Circuit.Components.Single(component => component.Id == id).Params[name];
}
