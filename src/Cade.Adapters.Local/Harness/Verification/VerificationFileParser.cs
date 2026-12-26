using Cade.Application.Verification;
using Cade.Application.Verification.Checks;
using Cade.Application.Verification.Diff;
using Cade.Application.Verification.Ladder;
using Cade.Domain;
using static Cade.Adapters.Local.Harness.ProjectFiles;

namespace Cade.Adapters.Local.Harness.Verification;

internal static class VerificationFileParser
{
    private const int MaxCheckNameLength = 40;
    private const int MaxTimeoutSeconds = 7200;

    public static VerificationRules Parse(string project, string path, string json)
    {
        var document = Deserialize<VerificationDocument>(path, json);
        var names = new HashSet<string>(StringComparer.Ordinal);
        var verifiers = Checks(path, document.Verifiers, names);
        if (verifiers.Count == 0)
        {
            throw Invalid(path, "verifiers must hold at least one check");
        }

        var architecture = Checks(path, document.Architecture, names);
        var size = document.SizeLimit;
        if (new[] { size.ProductionFiles, size.ProductionLines, size.TestFiles, size.TestLines }.Any(value => value < 1))
        {
            throw Invalid(path, "sizeLimit values must be at least 1");
        }

        var integrity = document.Integrity;
        RejectEmptyMarkers(path, "testCaseMarkers", integrity.TestCaseMarkers);
        RejectEmptyMarkers(path, "skipMarkers", integrity.SkipMarkers);
        RejectEmptyMarkers(path, "assertionMarkers", integrity.AssertionMarkers);

        var testFiles = Globs(path, document.TestFiles);
        var sizeLimit = Size(path, size);
        var integrityRules = Integrity(path, integrity);
        var specification = document.Specification is null ? null : Specification(path, document.Specification);
        var review = Review(path, document.Review);

        return new VerificationRules(
            Project: project,
            Checks: verifiers,
            Architecture: architecture,
            TestFiles: testFiles,
            SizeLimit: sizeLimit,
            Integrity: integrityRules,
            Specification: specification,
            Review: review);
    }

    private static SizeLimit Size(string path, SizeLimitDocument size) =>
        new(
            ProductionFiles: size.ProductionFiles,
            ProductionLines: size.ProductionLines,
            TestFiles: size.TestFiles,
            TestLines: size.TestLines,
            Ignored: Globs(path, size.Ignored));

    private static IntegrityRules Integrity(string path, IntegrityDocument integrity) =>
        new(
            TestCaseMarkers: integrity.TestCaseMarkers,
            SkipMarkers: integrity.SkipMarkers,
            AssertionMarkers: integrity.AssertionMarkers,
            ConfigFiles: Globs(path, integrity.ConfigFiles));

    private static ReviewDiffRules Review(string path, ReviewDocument review) =>
        new(
            ShownInFull: Globs(path, review.ShownInFull),
            NotShown: Globs(path, review.NotShown),
            PackageLocks: Globs(path, review.PackageLocks));

    private static List<CheckCommand> Checks(string path, List<CheckDocument> documents, HashSet<string> names)
    {
        var checks = new List<CheckCommand>();
        foreach (var check in documents)
        {
            if (!Slug.TryParse(check.Name, out _) || check.Name.Length > MaxCheckNameLength)
            {
                throw Invalid(path,
                    $"check name '{check.Name}' must be lowercase words joined by '-' "
                    + $"and at most {MaxCheckNameLength} characters");
            }

            if (!names.Add(check.Name))
            {
                throw Invalid(path, $"check name '{check.Name}' is used twice");
            }

            if (string.IsNullOrWhiteSpace(check.Run))
            {
                throw Invalid(path, $"check '{check.Name}' needs a run command");
            }

            if (check.TimeoutSeconds is < 1 or > MaxTimeoutSeconds)
            {
                throw Invalid(path, $"check '{check.Name}' timeoutSeconds must be between 1 and {MaxTimeoutSeconds}");
            }

            checks.Add(new CheckCommand(check.Name, check.Run, check.TimeoutSeconds));
        }

        return checks;
    }

    private static void RejectEmptyMarkers(string path, string list, List<string> markers)
    {
        if (markers.Any(marker => marker.Length == 0))
        {
            throw Invalid(path, $"{list} must not hold an empty marker");
        }
    }

    private static SpecificationRules Specification(string path, SpecificationDocument document)
    {
        var pending = document.PendingFile;
        if (pending.Length == 0 || pending.StartsWith('/') || pending.Contains('\\') || pending.Split('/').Contains(".."))
        {
            throw Invalid(path, "specification pendingFile must be a relative path without '..'");
        }

        var scenarios = Globs(path, document.Scenarios);
        var driver = Globs(path, document.Driver);
        if (scenarios.Concat(driver).Any(glob => glob.Matches(pending)))
        {
            throw Invalid(path, "specification pendingFile must not match a scenario or driver pattern");
        }

        return new SpecificationRules(scenarios, driver, pending);
    }
}
