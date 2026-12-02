namespace TerminkoBackend.Domain;

public class GroupMember
{
    public Guid GroupId { get; private set; }
    public Guid UserId { get; private set; }
    public GroupRole Role { get; private set; }
    public DateTime JoinedAtUtc { get; private set; }

    public User User { get; private set; } = null!;

    // Required by EF Core.
    private GroupMember() { }

    // Internal: members are created only through Group, which enforces the rules.
    internal GroupMember(Guid groupId, Guid userId, GroupRole role)
    {
        GroupId = groupId;
        UserId = userId;
        Role = role;
        JoinedAtUtc = DateTime.UtcNow;
    }

    public bool IsAdmin => Role == GroupRole.Admin;

    internal void ChangeRole(GroupRole role) => Role = role;
}
