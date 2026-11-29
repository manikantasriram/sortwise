namespace Sortwise.Core;

/// <summary>Ready-made rules ("recipes") users can add with one click.</summary>
public static class Presets
{
    public sealed record Preset(string Title, string Description, Func<Rule> Create);

    public static Rule SmartSort() => new()
    {
        Name = "Smart rename and sort by type",
        Actions = { new() { Type = ActionType.SmartRename }, new() { Type = ActionType.MoveTo, Value = "{kind}" } },
    };

    public static readonly Preset[] All =
    {
        new("Smart rename + sort by type", "Gives every file a readable name and files it into photos, pdfs, installers…", SmartSort),
        new("Screenshots by month", "Moves screenshots to Pictures\\Screenshots\\2026-11", () => new Rule
        {
            Name = "Screenshots by month",
            Match = MatchMode.Any,
            Conditions = { new() { Field = ConditionField.Name, Op = ConditionOp.StartsWith, Value = "Screenshot, Screen Shot, Capture" } },
            Actions = { new() { Type = ActionType.MoveTo, Value = @"%USERPROFILE%\Pictures\Screenshots\{year}-{month}" } },
        }),
        new("Photos by date taken", "Files photos into Pictures\\2026\\11 using the camera date", () => new Rule
        {
            Name = "Photos by date taken",
            Conditions = { new() { Field = ConditionField.Kind, Op = ConditionOp.Is, Value = "Photos" } },
            Actions = { new() { Type = ActionType.MoveTo, Value = @"%USERPROFILE%\Pictures\{taken:yyyy}\{taken:MM}" } },
        }),
        new("Invoices and receipts", "PDFs named invoice / receipt / bill go to Documents\\Invoices\\2026", () => new Rule
        {
            Name = "Invoices and receipts",
            Conditions =
            {
                new() { Field = ConditionField.Kind, Op = ConditionOp.Is, Value = "PDFs" },
                new() { Field = ConditionField.Name, Op = ConditionOp.Contains, Value = "invoice, receipt, bill, statement" },
            },
            Actions = { new() { Type = ActionType.SmartRename }, new() { Type = ActionType.MoveTo, Value = @"%USERPROFILE%\Documents\Invoices\{year}" } },
        }),
        new("Extract zip files", "Unzips archives next to themselves, then files the .zip away", () => new Rule
        {
            Name = "Extract zip files",
            Conditions = { new() { Field = ConditionField.Extension, Op = ConditionOp.Is, Value = "zip" } },
            Actions = { new() { Type = ActionType.Unzip }, new() { Type = ActionType.MoveTo, Value = "archives" } },
        }),
        new("Clean up old installers", "Sends installers older than 30 days to the Recycle Bin", () => new Rule
        {
            Name = "Clean up old installers",
            Conditions =
            {
                new() { Field = ConditionField.Kind, Op = ConditionOp.Is, Value = "Installers" },
                new() { Field = ConditionField.ModifiedDaysAgo, Op = ConditionOp.GreaterThan, Value = "30" },
            },
            Actions = { new() { Type = ActionType.Recycle } },
        }),
        new("Big videos to Videos", "Videos over 500 MB move to your Videos folder", () => new Rule
        {
            Name = "Big videos to Videos",
            Conditions =
            {
                new() { Field = ConditionField.Kind, Op = ConditionOp.Is, Value = "Videos" },
                new() { Field = ConditionField.SizeMB, Op = ConditionOp.GreaterThan, Value = "500" },
            },
            Actions = { new() { Type = ActionType.MoveTo, Value = @"%USERPROFILE%\Videos" } },
        }),
        new("Tidy the Desktop", "Moves loose files (not shortcuts) into Desktop\\Sorted\\<type>", () => new Rule
        {
            Name = "Tidy the Desktop",
            Conditions = { new() { Field = ConditionField.Extension, Op = ConditionOp.IsNot, Value = "lnk, url, ini" } },
            Actions = { new() { Type = ActionType.MoveTo, Value = @"Sorted\{kind}" } },
        }),
    };
}
