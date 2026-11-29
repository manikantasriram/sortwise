using System.Text.Json.Serialization;

namespace Sortwise.Core;

public enum MatchMode { All, Any }

public enum ConditionField { Kind, Extension, Name, SizeMB, ModifiedDaysAgo, AddedDaysAgo, SourceSite }

public enum ConditionOp { Is, IsNot, Contains, NotContains, StartsWith, EndsWith, Matches, GreaterThan, LessThan }

public enum ActionType { SmartRename, Rename, MoveTo, CopyTo, Unzip, Recycle }

/// <summary>What Sortwise may do in a folder — the user's choice, enforced for every rule.</summary>
public enum FolderMode { SortAndRename, SortOnly, RenameOnly }

public sealed class Condition
{
    public ConditionField Field { get; set; } = ConditionField.Kind;
    public ConditionOp Op { get; set; } = ConditionOp.Is;
    public string Value { get; set; } = "";
}

public sealed class RuleAction
{
    public ActionType Type { get; set; } = ActionType.MoveTo;
    /// <summary>Folder template for Move/Copy, name template for Rename. Supports {tokens}.</summary>
    public string Value { get; set; } = "";
    /// <summary>Move/Copy: if an identical file already sits at the destination, recycle the incoming copy.</summary>
    public bool SkipDuplicates { get; set; } = true;
}

public sealed class Rule
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "New rule";
    public bool Enabled { get; set; } = true;
    public MatchMode Match { get; set; } = MatchMode.All;
    public List<Condition> Conditions { get; set; } = new();
    public List<RuleAction> Actions { get; set; } = new();

    public Rule Clone() => new()
    {
        Id = Id, Name = Name, Enabled = Enabled, Match = Match,
        Conditions = Conditions.Select(c => new Condition { Field = c.Field, Op = c.Op, Value = c.Value }).ToList(),
        Actions = Actions.Select(a => new RuleAction { Type = a.Type, Value = a.Value, SkipDuplicates = a.SkipDuplicates }).ToList(),
    };
}

public sealed class WatchedFolder
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Path { get; set; } = "";
    public bool Enabled { get; set; } = true;
    /// <summary>Files that existed before this moment are left alone unless the user runs "Organize now".</summary>
    public DateTime AddedUtc { get; set; } = DateTime.UtcNow;
    /// <summary>Sort and rename (default), only sort (names kept) or only rename (files stay put).</summary>
    public FolderMode Mode { get; set; } = FolderMode.SortAndRename;
    public List<Rule> Rules { get; set; } = new();

    [JsonIgnore] public string DisplayName => System.IO.Path.GetFileName(Path.TrimEnd('\\')) is { Length: > 0 } n ? n : Path;
}

public sealed class AppSettings
{
    public List<WatchedFolder> Folders { get; set; } = new();
    public bool LaunchAtStartup { get; set; } = true;
    public bool Notifications { get; set; } = true;
    public bool Paused { get; set; }
    public int SettleSeconds { get; set; } = 3;
    public string Theme { get; set; } = "System";
    public bool FirstRunDone { get; set; }
    public bool ExplorerMenu { get; set; } = true;
    /// <summary>Mode given to folders added from now on (incl. "Organize my whole PC").</summary>
    public FolderMode DefaultMode { get; set; } = FolderMode.SortAndRename;
    /// <summary>Pro: weekly quiet clean-up of old temp files and old installers (never anything needing admin).</summary>
    public bool AutoClean { get; set; }
    public DateTime LastAutoCleanUtc { get; set; }
    /// <summary>Notify when the Windows drive is nearly full.</summary>
    public bool LowDiskAlert { get; set; } = true;
    public DateTime LastLowDiskAlertUtc { get; set; }
    public DateTime? TrialStartedUtc { get; set; }
    public DateTime LastSeenUtc { get; set; } = DateTime.UtcNow;
}

public enum OpKind { Move, Copy, Recycle, Extract }

public sealed record FileOp(OpKind Kind, string From, string To);

public sealed class ActivityEntry
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public DateTime Time { get; set; } = DateTime.Now;
    public string Folder { get; set; } = "";
    public string RuleName { get; set; } = "";
    public string OriginalPath { get; set; } = "";
    public string FinalPath { get; set; } = "";
    public string Kind { get; set; } = "";
    public long Size { get; set; }
    public string Note { get; set; } = "";
    public bool Undone { get; set; }
    public List<FileOp> Ops { get; set; } = new();

    [JsonIgnore] public bool Recycled => Ops.Any(o => o.Kind == OpKind.Recycle);
    [JsonIgnore] public bool CanUndo => !Undone && Ops.Count > 0 && !Recycled;
}
