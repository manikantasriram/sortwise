using System.Collections.ObjectModel;
using System.Text.RegularExpressions;
using System.Windows;
using Sortwise.Core;
using Condition = Sortwise.Core.Condition;

namespace Sortwise.UI.Dialogs;

public sealed class ConditionRow : Observable
{
    private ConditionField _field;
    private ConditionOp _op;
    private string _value = "";

    public static List<Option<ConditionField>> AllFields { get; } =
        Enum.GetValues<ConditionField>().Select(f => new Option<ConditionField>(f, RuleEngine.FieldLabel(f))).ToList();

    private static readonly List<Option<ConditionOp>> TextOps = new[]
        { ConditionOp.Is, ConditionOp.IsNot, ConditionOp.Contains, ConditionOp.NotContains, ConditionOp.StartsWith, ConditionOp.EndsWith, ConditionOp.Matches }
        .Select(o => new Option<ConditionOp>(o, RuleEngine.OpLabel(o))).ToList();
    private static readonly List<Option<ConditionOp>> KindOps = new[] { ConditionOp.Is, ConditionOp.IsNot }
        .Select(o => new Option<ConditionOp>(o, RuleEngine.OpLabel(o))).ToList();
    private static readonly List<Option<ConditionOp>> NumberOps = new[] { ConditionOp.GreaterThan, ConditionOp.LessThan, ConditionOp.Is }
        .Select(o => new Option<ConditionOp>(o, RuleEngine.OpLabel(o))).ToList();

    public ConditionRow(Condition c) { _field = c.Field; _op = c.Op; _value = c.Value; }

    public List<Option<ConditionField>> Fields => AllFields;
    public string[] Kinds => FileKinds.All;

    public ConditionField Field
    {
        get => _field;
        set
        {
            if (!Set(ref _field, value)) return;
            Raise(nameof(Ops)); Raise(nameof(IsKind)); Raise(nameof(IsText)); Raise(nameof(Placeholder));
            if (!Ops.Any(o => o.Value == _op)) Op = Ops[0].Value;
            if (value == ConditionField.Kind) Value = "Photos";
            else if (RuleEngine.IsNumeric(value) && !double.TryParse(_value, out _)) Value = "30";
        }
    }

    public List<Option<ConditionOp>> Ops => _field == ConditionField.Kind ? KindOps : RuleEngine.IsNumeric(_field) ? NumberOps : TextOps;
    public ConditionOp Op { get => _op; set => Set(ref _op, value); }
    public string Value { get => _value; set => Set(ref _value, value); }
    public bool IsKind => _field == ConditionField.Kind;
    public bool IsText => !IsKind;

    public string Placeholder => _field switch
    {
        ConditionField.Extension => "pdf, docx  (comma = any of)",
        ConditionField.Name => "invoice, receipt",
        ConditionField.SourceSite => "linkedin, github.com",
        ConditionField.SizeMB => "500",
        _ => "30",
    };

    public Condition ToModel() => new() { Field = _field, Op = _op, Value = _value.Trim() };
}

public sealed class ActionRow : Observable
{
    private ActionType _type;
    private string _value;

    public static List<Option<ActionType>> AllTypes { get; } =
        Enum.GetValues<ActionType>().Select(t => new Option<ActionType>(t, RuleEngine.ActionLabel(t))).ToList();

    public ActionRow(RuleAction a) { _type = a.Type; _value = a.Value; SkipDuplicates = a.SkipDuplicates; }

    public List<Option<ActionType>> Types => AllTypes;
    public bool SkipDuplicates { get; set; }

    public ActionType Type
    {
        get => _type;
        set
        {
            if (!Set(ref _type, value)) return;
            Raise(nameof(NeedsValue)); Raise(nameof(NoValue)); Raise(nameof(IsFolder)); Raise(nameof(Placeholder)); Raise(nameof(Explain));
            if (value is ActionType.MoveTo or ActionType.CopyTo && _value.Length == 0) Value = "{kind}";
            if (value == ActionType.Rename && _value.Length == 0) Value = "{smart}";
        }
    }

    public string Value { get => _value; set => Set(ref _value, value); }
    public bool NeedsValue => _type is ActionType.MoveTo or ActionType.CopyTo or ActionType.Rename;
    public bool NoValue => !NeedsValue;
    public bool IsFolder => _type is ActionType.MoveTo or ActionType.CopyTo;

    public string Placeholder => _type == ActionType.Rename ? "{date}_{smart}" : @"{kind}   or   D:\Archive\{year}";

    public string Explain => _type switch
    {
        ActionType.SmartRename => "Readable name from app info, music tags, the download link or the document title",
        ActionType.Unzip => "Extracts .zip files into a folder next to them",
        ActionType.Recycle => "Moves the file to the Recycle Bin — you can restore it from there",
        _ => "",
    };

    public RuleAction ToModel() => new() { Type = _type, Value = _value.Trim(), SkipDuplicates = SkipDuplicates };
}

public partial class RuleEditorWindow
{
    private readonly Rule _rule;
    private readonly ObservableCollection<ConditionRow> _conditions;
    private readonly ObservableCollection<ActionRow> _actions;

    private RuleEditorWindow(Rule rule, bool isNew)
    {
        InitializeComponent();
        _rule = rule;
        Bar.Title = isNew ? "New rule" : "Edit rule";
        NameBox.Text = rule.Name;
        MatchBox.SelectedIndex = rule.Match == MatchMode.Any ? 1 : 0;
        _conditions = new(rule.Conditions.Select(c => new ConditionRow(c)));
        _actions = new(rule.Actions.Select(a => new ActionRow(a)));
        ConditionsList.ItemsSource = _conditions;
        ActionsList.ItemsSource = _actions;
        TokenHelp.Text = Templates.Help;
        _conditions.CollectionChanged += (_, _) => UpdateHints();
        UpdateHints();
        Loaded += (_, _) => { NameBox.Focus(); NameBox.SelectAll(); };
    }

    /// <summary>Shows the editor. Returns the edited rule, or null if cancelled.</summary>
    public static Rule? Edit(Rule rule, bool isNew)
    {
        var w = new RuleEditorWindow(rule, isNew) { Owner = App.Shell };
        return w.ShowDialog() == true ? w._rule : null;
    }

    private void UpdateHints() => NoConditions.Visibility = _conditions.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

    private void AddCondition_Click(object sender, RoutedEventArgs e) =>
        _conditions.Add(new ConditionRow(new Condition { Field = ConditionField.Kind, Op = ConditionOp.Is, Value = "Photos" }));

    private void RemoveCondition_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is ConditionRow row) _conditions.Remove(row);
    }

    private void AddAction_Click(object sender, RoutedEventArgs e) =>
        _actions.Add(new ActionRow(new RuleAction { Type = ActionType.MoveTo, Value = "{kind}" }));

    private void RemoveAction_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is ActionRow row) _actions.Remove(row);
    }

    private void Browse_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is not ActionRow row) return;
        var dlg = new Microsoft.Win32.OpenFolderDialog { Title = "Move files to…" };
        if (dlg.ShowDialog(this) == true) row.Value = dlg.FolderName;
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        string? error = null;
        if (string.IsNullOrWhiteSpace(NameBox.Text)) error = "Give the rule a name.";
        else if (_actions.Count == 0) error = "Add at least one action.";
        else if (_actions.Any(a => a.NeedsValue && string.IsNullOrWhiteSpace(a.Value))) error = "Fill in the folder or name for each action.";
        else if (_conditions.Any(c => c.Op == ConditionOp.Matches && !IsValidRegex(c.Value))) error = "One of the patterns is not a valid regular expression.";
        else if (_conditions.Any(c => RuleEngine.IsNumeric(c.Field) && !double.TryParse(c.Value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out _)))
            error = "Size and day conditions need a number, like 30.";

        if (error != null)
        {
            ErrorText.Text = error;
            ErrorText.Visibility = Visibility.Visible;
            return;
        }

        _rule.Name = NameBox.Text.Trim();
        _rule.Match = MatchBox.SelectedIndex == 1 ? MatchMode.Any : MatchMode.All;
        _rule.Conditions = _conditions.Select(c => c.ToModel()).ToList();
        _rule.Actions = _actions.Select(a => a.ToModel()).ToList();
        DialogResult = true;
    }

    private static bool IsValidRegex(string p)
    {
        try { _ = new Regex(p); return true; } catch { return false; }
    }
}
