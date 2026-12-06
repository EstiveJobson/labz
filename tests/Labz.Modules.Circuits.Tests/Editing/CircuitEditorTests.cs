using Labz.Core.Project;
using Labz.Modules.Circuits.Drawing;
using Labz.Modules.Circuits.Editing;
using Labz.Modules.Circuits.Library;
using Labz.Modules.Circuits.Model;
using Labz.Modules.Circuits.Project;

namespace Labz.Modules.Circuits.Tests.Editing;

public sealed class CircuitEditorTests
{
    // CIR-1 (core part): all 10 types can be placed, configured with unit-checked params and saved.
    [Fact]
    public void All_ten_types_are_placed_configured_saved_and_reloaded()
    {
        var editor = new CircuitEditor(EmptyProject());
        var settings = new Dictionary<string, (string Name, string Text)>(StringComparer.Ordinal)
        {
            [ComponentLibrary.Resistor] = ("resistance", "4,7 kΩ"),
            [ComponentLibrary.Capacitor] = ("capacitance", "100 nF"),
            [ComponentLibrary.Inductor] = ("inductance", "2,2 mH"),
            [ComponentLibrary.Diode] = ("BV", "75 V"),
            [ComponentLibrary.Led] = ("forwardVoltage", "3,1 V"),
            [ComponentLibrary.DcVoltageSource] = ("voltage", "9 V"),
            [ComponentLibrary.SolarPanel] = ("ratedPower", "20 W"),
            [ComponentLibrary.Battery] = ("capacity", "12 Ah"),
            [ComponentLibrary.Switch] = ("state", ComponentLibrary.SwitchClosed),
        };

        var x = 0;
        foreach (var definition in ComponentLibrary.All)
        {
            var id = Assert.Single(editor.AddComponent(definition.Type, x, 100).Components);
            if (settings.TryGetValue(definition.Type, out var setting))
            {
                editor.SetParam(id, setting.Name, setting.Text);
            }

            x += 160;
        }

        Assert.Equal(["R1", "C1", "IND1", "D1", "L1", "V1", "PV1", "BAT1", "S1", "GND1"], editor.Circuit.Components.Select(component => component.Id));
        var saved = ProjectLoader.Save(editor.Project);
        var reloaded = ProjectLoader.Load(saved);

        Assert.Equal(ProjectLoadStatus.Success, reloaded.Status);
        Assert.Equal(saved, ProjectLoader.Save(reloaded.Document!));
        var components = reloaded.Document!.Modules.Circuits.Components;
        Assert.Equal("4,7 kΩ", components.Single(component => component.Id == "R1").Params["resistance"]);
        Assert.Equal("closed", components.Single(component => component.Id == "S1").Params["state"]);
        Assert.Equal(["g"], components.Single(component => component.Id == "GND1").Pins);
        var mapped = CircuitProjectMapper.Map(reloaded.Document!);
        Assert.Empty(mapped.Problems);
        Assert.Equal(4700, mapped.Model!.Component("R1").Value("resistance"), 9);
    }

    [Fact]
    public void A_placed_component_snaps_to_the_grid_and_gets_the_next_free_id()
    {
        var editor = new CircuitEditor(EmptyProject());

        editor.AddComponent(ComponentLibrary.Resistor, 0, 0);
        editor.AddComponent(ComponentLibrary.Resistor, 0, 0);
        editor.DeleteComponent("R1");
        var scope = editor.AddComponent(ComponentLibrary.Resistor, 47, -31);

        Assert.Equal(["R1"], scope.Components);
        var resistor = editor.Circuit.Components.Single(component => component.Id == "R1");
        Assert.Equal((40d, -40d), (resistor.Layout.X, resistor.Layout.Y));
        Assert.Equal("1 kΩ", resistor.Params["resistance"]);
    }

    [Theory]
    [InlineData("resistance", "abc")]
    [InlineData("resistance", "10 V")]
    [InlineData("resistance", "")]
    [InlineData("nope", "1 Ω")]
    public void A_bad_value_is_refused_in_ptbr_and_changes_nothing(string name, string text)
    {
        var editor = new CircuitEditor(EmptyProject());
        editor.AddComponent(ComponentLibrary.Resistor, 0, 0);
        var before = Snapshot(editor);
        var version = editor.Version;

        var error = Assert.Throws<EditException>(() => editor.SetParam("R1", name, text));

        Assert.Contains("R1", error.Message, StringComparison.Ordinal);
        Assert.Equal(before, Snapshot(editor));
        Assert.Equal(version, editor.Version);
        Assert.Equal(1, UndoDepth(editor));
    }

    [Fact]
    public void Clearing_an_optional_parameter_goes_back_to_its_default()
    {
        var editor = new CircuitEditor(EmptyProject());
        editor.AddComponent(ComponentLibrary.Resistor, 0, 0);
        editor.SetParam("R1", "powerRating", "1 W");

        editor.SetParam("R1", "powerRating", "  ");

        Assert.False(editor.Circuit.Components[0].Params.ContainsKey("powerRating"));
    }

    [Fact]
    public void A_bad_switch_state_lists_the_choices_in_ptbr()
    {
        var editor = new CircuitEditor(EmptyProject());
        editor.AddComponent(ComponentLibrary.Switch, 0, 0);

        var error = Assert.Throws<EditException>(() => editor.SetParam("S1", "state", "on"));

        Assert.Contains("aberta, fechada", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Connecting_pins_creates_extends_and_merges_nets()
    {
        var editor = Three();

        editor.ConnectPins(Pin("R1", "2"), Pin("R2", "1"));
        editor.ConnectPins(Pin("R3", "1"), Pin("R3", "2"));
        var scope = editor.ConnectPins(Pin("R2", "1"), Pin("R3", "2"));

        var net = Assert.Single(editor.Circuit.Nets);
        Assert.Equal("N1", net.Id);
        Assert.Equal(["R1.2", "R2.1", "R3.1", "R3.2"], net.Connections.Select(pin => $"{pin.ComponentId}.{pin.Pin}"));
        Assert.Equal(["N1", "N2"], scope.Nets);
    }

    [Fact]
    public void Connecting_refuses_same_pin_unknown_pin_and_pins_already_joined()
    {
        var editor = Three();
        editor.ConnectPins(Pin("R1", "2"), Pin("R2", "1"));
        var before = Snapshot(editor);

        Assert.Equal("Escolha dois pinos diferentes para ligar.", Assert.Throws<EditException>(() => editor.ConnectPins(Pin("R1", "1"), Pin("R1", "1"))).Message);
        Assert.Equal("O componente R1 não tem o pino \"A\".", Assert.Throws<EditException>(() => editor.ConnectPins(Pin("R1", "A"), Pin("R2", "2"))).Message);
        Assert.Equal("Esses pinos já estão ligados.", Assert.Throws<EditException>(() => editor.ConnectPins(Pin("R2", "1"), Pin("R1", "2"))).Message);
        Assert.Equal("O componente R9 não existe mais.", Assert.Throws<EditException>(() => editor.ConnectPins(Pin("R9", "1"), Pin("R2", "2"))).Message);
        Assert.Equal(before, Snapshot(editor));
    }

    [Fact]
    public void Deleting_a_wire_splits_its_net_at_that_wire()
    {
        // Pins 1 of R1, R2, R3 and R4 on a line: the tree is R1-R2-R3-R4.
        var editor = new CircuitEditor(EmptyProject());
        for (var index = 0; index < 4; index++)
        {
            editor.AddComponent(ComponentLibrary.Resistor, index * 200, 0);
        }

        editor.ConnectPins(Pin("R1", "1"), Pin("R2", "1"));
        editor.ConnectPins(Pin("R2", "1"), Pin("R3", "1"));
        editor.ConnectPins(Pin("R3", "1"), Pin("R4", "1"));
        Assert.Equal(["N1:R2.1", "N1:R3.1", "N1:R4.1"], WireRouter.RouteAll(editor.Circuit).Select(wire => wire.Id));

        var scope = editor.DeleteWire("N1:R3.1");

        Assert.Equal(["N1", "N2"], editor.Circuit.Nets.Select(net => net.Id));
        Assert.Equal(["R1.1", "R2.1"], Pins(editor.Circuit.Nets[0]));
        Assert.Equal(["R3.1", "R4.1"], Pins(editor.Circuit.Nets[1]));
        Assert.Equal(["N1", "N2"], scope.Nets);
    }

    [Fact]
    public void Deleting_the_only_wire_of_a_net_removes_the_net()
    {
        var editor = Three();
        editor.ConnectPins(Pin("R1", "2"), Pin("R2", "1"));

        editor.DeleteWire("N1:R2.1");

        Assert.Empty(editor.Circuit.Nets);
        Assert.Equal("Esse fio não existe mais.", Assert.Throws<EditException>(() => editor.DeleteWire("N1:R2.1")).Message);
    }

    [Fact]
    public void Deleting_a_component_removes_its_pins_its_lone_nets_and_its_usage()
    {
        var editor = new CircuitEditor(EmptyProject());
        editor.AddComponent(ComponentLibrary.SolarPanel, 0, 0);
        editor.AddComponent(ComponentLibrary.Resistor, 200, 0);
        editor.AddComponent(ComponentLibrary.Resistor, 400, 0);
        editor.ConnectPins(Pin("PV1", "+"), Pin("R1", "1"));
        editor.ConnectPins(Pin("R1", "2"), Pin("R2", "1"));
        editor.ConnectPins(Pin("R1", "2"), Pin("PV1", "-"));
        editor.SetUsage("PV1", "5 h");

        var scope = editor.DeleteComponent("PV1");

        Assert.Equal(["R1", "R2"], editor.Circuit.Components.Select(component => component.Id));
        Assert.Equal(["R1.2", "R2.1"], Pins(Assert.Single(editor.Circuit.Nets)));
        Assert.Empty(editor.Circuit.UsageProfiles);
        Assert.Equal(["PV1"], scope.RemovedComponents);
        Assert.True(scope.Usage);
    }

    [Fact]
    public void Rotating_turns_90_degrees_clockwise_and_keeps_pin_1()
    {
        var editor = Three();
        for (var turn = 1; turn <= 4; turn++)
        {
            editor.RotateComponent("R1");
            Assert.Equal((turn * 90) % 360, editor.Circuit.Components[0].Layout.Rotation);
        }

        Assert.Equal((0d, 0d), (editor.Circuit.Components[0].Layout.X, editor.Circuit.Components[0].Layout.Y));
    }

    [Theory]
    [InlineData("6 h", 6)]
    [InlineData("6", 6)]
    [InlineData("4,5", 4.5)]
    [InlineData("90 min", 1.5)]
    [InlineData("0", 0)]
    [InlineData("24 h", 24)]
    public void Usage_hours_are_read_with_or_without_the_unit(string text, double hours)
    {
        var editor = new CircuitEditor(EmptyProject());

        editor.SetUsage(UsageSettings.LoadTarget, text);

        Assert.Equal(hours, Assert.Single(editor.Circuit.UsageProfiles).HoursPerDay, 9);
    }

    [Theory]
    [InlineData("LOAD", "25 h", "As horas por dia devem ficar entre 0 h e 24 h.")]
    [InlineData("LOAD", "-1", "As horas por dia devem ficar entre 0 h e 24 h.")]
    [InlineData("R1", "5 h", "R1 não é a carga nem um painel solar do circuito.")]
    public void Bad_usage_is_refused_in_ptbr(string target, string text, string message)
    {
        var editor = Three();

        var error = Assert.Throws<EditException>(() => editor.SetUsage(target, text));

        Assert.Equal(message, error.Message);
        Assert.Empty(editor.Circuit.UsageProfiles);
    }

    [Fact]
    public void Bad_usage_text_explains_why()
    {
        var error = Assert.Throws<EditException>(() => new CircuitEditor(EmptyProject()).SetUsage("LOAD", "seis"));

        Assert.StartsWith("Não foi possível ler as horas: ", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Clearing_usage_removes_the_entry()
    {
        var editor = new CircuitEditor(EmptyProject());
        editor.SetUsage("LOAD", "6 h");

        editor.SetUsage("LOAD", "");

        Assert.Empty(editor.Circuit.UsageProfiles);
    }

    [Fact]
    public void A_move_snaps_and_reports_the_wires_of_its_nets()
    {
        var editor = Three();
        editor.ConnectPins(Pin("R1", "2"), Pin("R2", "1"));

        var scope = editor.MoveComponent("R2", 251, 89);

        Assert.Equal((260d, 80d), (editor.Circuit.Components[1].Layout.X, editor.Circuit.Components[1].Layout.Y));
        Assert.Equal(["R2"], scope.Components);
        Assert.Equal(["N1"], scope.Nets);
    }

    [Fact]
    public void A_whole_drag_is_one_undo_step()
    {
        var editor = Three();
        var depth = UndoDepth(editor);

        editor.MoveComponent("R1", 20, 0, dragging: true);
        editor.MoveComponent("R1", 40, 0, dragging: true);
        editor.MoveComponent("R1", 60, 20, dragging: true);
        editor.MoveComponent("R1", 80, 20);

        Assert.Equal(depth + 1, UndoDepth(editor));
        editor.Undo();
        Assert.Equal((0d, 0d), (editor.Circuit.Components[0].Layout.X, editor.Circuit.Components[0].Layout.Y));

        // A new drag after the first one ended is its own step.
        editor.Redo();
        editor.MoveComponent("R1", 100, 20, dragging: true);
        editor.MoveComponent("R1", 120, 20);
        Assert.Equal(depth + 2, UndoDepth(editor));
    }

    [Fact]
    public void A_move_to_the_same_grid_point_is_not_an_undo_step()
    {
        var editor = Three();
        var depth = UndoDepth(editor);
        var version = editor.Version;

        var scope = editor.MoveComponent("R1", 4, -3);

        Assert.Equal(["R1"], scope.Components);
        Assert.Equal(depth, UndoDepth(editor));
        Assert.Equal(version, editor.Version);
    }

    // CIR-2 (core part): undo and redo cover place, move, wire, delete and value edit, for at least 50 steps.
    [Fact]
    public void Undo_and_redo_cover_every_edit_for_more_than_fifty_steps()
    {
        var editor = new CircuitEditor(EmptyProject());
        var states = new List<string> { Snapshot(editor) };
        void Step(Action edit)
        {
            edit();
            states.Add(Snapshot(editor));
        }

        for (var round = 0; round < 6; round++)
        {
            var a = string.Empty;
            var b = string.Empty;
            Step(() => a = editor.AddComponent(ComponentLibrary.Resistor, round * 200, 0).Components.Single());
            Step(() => b = editor.AddComponent(ComponentLibrary.Resistor, round * 200, 200).Components.Single());
            Step(() => editor.MoveComponent(b, (round * 200) + 40, 240));
            Step(() => editor.ConnectPins(Pin(a, "2"), Pin(b, "1")));
            Step(() => editor.SetParam(a, "resistance", "220 Ω"));
            Step(() => editor.RotateComponent(b));
            Step(() => editor.SetUsage("LOAD", $"{round + 1} h"));
            Step(() => editor.DeleteWire(WireRouter.RouteAll(editor.Circuit).First(wire => wire.To.ComponentId == b || wire.From.ComponentId == b).Id));
            Step(() => editor.DeleteComponent(b));
        }

        Assert.True(states.Count - 1 >= 50);
        Assert.False(editor.CanRedo);

        for (var index = states.Count - 2; index >= 0; index--)
        {
            editor.Undo();
            Assert.Equal(states[index], Snapshot(editor));
        }

        Assert.False(editor.CanUndo);
        Assert.Equal("Não há nada para desfazer.", Assert.Throws<EditException>(editor.Undo).Message);

        for (var index = 1; index < states.Count; index++)
        {
            editor.Redo();
            Assert.Equal(states[index], Snapshot(editor));
        }

        Assert.Equal("Não há nada para refazer.", Assert.Throws<EditException>(editor.Redo).Message);
    }

    [Fact]
    public void A_new_edit_clears_redo()
    {
        var editor = Three();
        editor.Undo();
        Assert.True(editor.CanRedo);

        editor.RotateComponent("R1");

        Assert.False(editor.CanRedo);
    }

    [Fact]
    public void History_keeps_the_last_hundred_steps()
    {
        var editor = new CircuitEditor(EmptyProject());
        editor.AddComponent(ComponentLibrary.Resistor, 0, 0);
        for (var step = 0; step < CircuitEditor.HistoryLimit + 20; step++)
        {
            editor.RotateComponent("R1");
        }

        Assert.Equal(CircuitEditor.HistoryLimit, UndoDepth(editor));
    }

    [Fact]
    public void Dirty_follows_the_saved_version_through_undo_and_redo()
    {
        var editor = new CircuitEditor(EmptyProject());
        Assert.False(editor.IsDirty);

        editor.AddComponent(ComponentLibrary.Resistor, 0, 0);
        Assert.True(editor.IsDirty);
        editor.MarkSaved();
        Assert.False(editor.IsDirty);

        editor.Undo();
        Assert.True(editor.IsDirty);
        editor.Redo();
        Assert.False(editor.IsDirty);
    }

    [Fact]
    public void Ref1_edits_keep_a_valid_project_file()
    {
        var editor = new CircuitEditor(Samples.Ref1Document());

        editor.SetParam("R1", "resistance", "120 Ω");
        editor.MoveComponent("BAT1", 460, 360);
        editor.ConnectPins(Pin("S1", "1"), Pin("S2", "2"));
        editor.DeleteComponent("L10C");

        Assert.Equal(ProjectLoadStatus.Success, ProjectLoader.Load(ProjectLoader.Save(editor.Project)).Status);
    }

    internal static ProjectDocument EmptyProject() => new()
    {
        Id = "7b0c2f9e-1d3a-4c5b-9e8f-0a1b2c3d4e5f",
        Name = "Teste",
        CreatedAt = new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.FromHours(-3)),
    };

    private static CircuitEditor Three()
    {
        var editor = new CircuitEditor(EmptyProject());
        editor.AddComponent(ComponentLibrary.Resistor, 0, 0);
        editor.AddComponent(ComponentLibrary.Resistor, 200, 0);
        editor.AddComponent(ComponentLibrary.Resistor, 400, 0);
        return editor;
    }

    private static PinRef Pin(string componentId, string pin) => new(componentId, pin);

    private static string[] Pins(NetDocument net) => [.. net.Connections.Select(pin => $"{pin.ComponentId}.{pin.Pin}")];

    private static string Snapshot(CircuitEditor editor) => ProjectJson.Serialize(editor.Project);

    private static int UndoDepth(CircuitEditor editor) => editor.UndoCount;
}
