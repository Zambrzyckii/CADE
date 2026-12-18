namespace Cade.Domain.Reviews;

public static class ReviewApprovalNames
{
    private static readonly EnumNames<ReviewApproval> Table = new(new Dictionary<ReviewApproval, string>
    {
        [ReviewApproval.Approve] = "approve",
        [ReviewApproval.RequestChanges] = "request_changes",
    });

    public static string Name(ReviewApproval approval) => Table.Name(approval);

    public static ReviewApproval Parse(string name) => Table.Parse(name);

    public static bool TryParse(string name, out ReviewApproval approval) => Table.TryParse(name, out approval);
}
