namespace Labz.Modules.Circuits;

/// <summary>Stable codes of the problems the Circuits module reports.</summary>
public static class ProblemCodes
{
    // Reading the project file.
    public const string UnknownType = "unknown_type";
    public const string WrongPins = "wrong_pins";
    public const string UnknownParameter = "unknown_parameter";
    public const string MissingParameter = "missing_parameter";
    public const string BadValue = "bad_value";

    // Validator (CIR-4).
    public const string UnconnectedPin = "unconnected_pin";
    public const string MissingGround = "missing_ground";
    public const string FloatingNode = "floating_node";
    public const string SourceShorted = "source_shorted";
    public const string SourceLoop = "source_loop";
    public const string LedWithoutResistor = "led_without_resistor";
    public const string OutOfRange = "out_of_range";

    // Solver.
    public const string NoConvergence = "no_convergence";
    public const string Singular = "singular";
    public const string LedOff = "led_off";
    public const string UndeterminedNode = "undetermined_node";
    public const string PowerBalance = "power_balance";

    // Simulation (R5).
    public const string SimulationSetting = "simulation_setting";
    public const string SimulationWarning = "simulation_warning";
    public const string SimulationNoCutoff = "simulation_no_cutoff";

    // Assistant proposals (R6, old SPEC §7.4). The mapper and validator codes above apply too.
    public const string InvalidJson = "invalid_json";
    public const string Schema = "schema";
    public const string DuplicateId = "duplicate_id";
    public const string DuplicateParameter = "duplicate_parameter";
    public const string DuplicateNet = "duplicate_net";
    public const string UnknownComponent = "unknown_component";
    public const string UnknownPin = "unknown_pin";
    public const string PinReused = "pin_reused";
    public const string GroundNet = "ground_net";
    public const string BadUsage = "bad_usage";
    public const string ChangeTarget = "change_target";
    public const string ChangeDuplicate = "change_duplicate";
    public const string ChangeStale = "change_stale";

    // Power rating (CIR-7).
    public const string RatingWarning = "rating_warning";
    public const string RatingExceeded = "rating_exceeded";
}
