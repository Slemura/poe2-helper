namespace PoeHelper.Domain.Crafting;

public sealed record StepResult(
    Phrase Label, IReadOnlyList<string> Currencies, double Good, double Risk, StepGoal GoodLabel, Phrase? Unavailable,
    IReadOnlyList<(string Text, double Chance)> Outcomes, bool Repeatable, bool Approximate = false, StepSpec? Spec = null,
    Phrase? Warning = null, IReadOnlyList<(string Currency, double Count)>? Plan = null, IReadOnlyList<MissLoop>? Loops = null);

// Strips: expected times a target the attempt cannot roll is annulled and has to be brought back another way (by ladder).
public sealed record MissLoop(string How, IReadOnlyList<(string Currency, double Count)> Expected, double Risk,
    IReadOnlyDictionary<string, double>? Strips = null);

public enum StepGoal { Target, FixTarget, RemoveExtra, ForChaos, TargetValues, MakeRare }

public enum StepAction { Add, Chaos, Annul, Fracture, Desecrate, Essence, Divine }

public enum RemoveRule { Any, Lowest, Prefix, Suffix, Desecrated }

public sealed record StepSpec(StepAction Action, int MinLevel = 0, AffixKind? Only = null, int Count = 1,
    RemoveRule Remove = RemoveRule.Any, string? Rarity = null, string? Lord = null, AffixMod? Essence = null, bool Echo = false,
    AffixKind? Fill = null);
