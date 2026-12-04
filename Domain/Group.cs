using System.Security.Cryptography;

namespace TerminkoBackend.Domain;

public class Group
{
    public const int NameMaxLength = 80;
    public const int InviteCodeLength = 8;
    public const int TimeZoneIdMaxLength = 64;

    // No 0/O, 1/I/L — easier to read and type from a phone.
    private const string InviteCodeAlphabet = "ABCDEFGHJKMNPQRSTUVWXYZ23456789";

    private readonly List<GroupMember> _members = [];

    public Guid Id { get; private set; }
    public string Name { get; private set; } = null!;
    public string InviteCode { get; private set; } = null!;
    public string TimeZoneId { get; private set; } = null!;
    public DateTime CreatedAtUtc { get; private set; }

    public IReadOnlyCollection<GroupMember> Members => _members.AsReadOnly();

    // Required by EF Core.
    private Group() { }

    public Group(string name, string timeZoneId, Guid creatorUserId)
    {
        Id = Guid.CreateVersion7();
        Rename(name);
        SetTimeZone(timeZoneId);
        InviteCode = GenerateInviteCode();
        CreatedAtUtc = DateTime.UtcNow;

        _members.Add(new GroupMember(Id, creatorUserId, GroupRole.Admin));
    }

    public void Rename(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new ArgumentException("Group name must not be empty.", nameof(name));
        }

        string trimmed = name.Trim();
        if (trimmed.Length > NameMaxLength)
        {
            throw new ArgumentException($"Group name can have at most {NameMaxLength} characters.", nameof(name));
        }

        Name = trimmed;
    }

    public void SetTimeZone(string timeZoneId)
    {
        // Accepts IANA ids such as "Europe/Zagreb" (on Windows too, .NET 6+).
        if (string.IsNullOrWhiteSpace(timeZoneId) ||
            timeZoneId.Length > TimeZoneIdMaxLength ||
            !TimeZoneInfo.TryFindSystemTimeZoneById(timeZoneId, out _))
        {
            throw new ArgumentException($"Unknown time zone '{timeZoneId}'.", nameof(timeZoneId));
        }

        TimeZoneId = timeZoneId;
    }

    public void RegenerateInviteCode() => InviteCode = GenerateInviteCode();

    public bool IsMember(Guid userId) => _members.Any(m => m.UserId == userId);

    public bool IsAdmin(Guid userId) => _members.Any(m => m.UserId == userId && m.IsAdmin);

    public GroupMember AddMember(Guid userId)
    {
        if (IsMember(userId))
        {
            throw new DomainException("User is already a member of this group.");
        }

        GroupMember member = new(Id, userId, GroupRole.Member);
        _members.Add(member);
        return member;
    }

    public void RemoveMember(Guid userId)
    {
        GroupMember member = GetMember(userId);
        EnsureNotLastAdmin(member);
        _members.Remove(member);
    }

    public void ChangeRole(Guid userId, GroupRole role)
    {
        GroupMember member = GetMember(userId);
        if (member.Role == role)
        {
            return;
        }

        if (role != GroupRole.Admin)
        {
            EnsureNotLastAdmin(member);
        }

        member.ChangeRole(role);
    }

    private GroupMember GetMember(Guid userId) =>
        _members.SingleOrDefault(m => m.UserId == userId)
        ?? throw new DomainException("User is not a member of this group.");

    private void EnsureNotLastAdmin(GroupMember member)
    {
        if (member.IsAdmin && _members.Count(m => m.IsAdmin) == 1)
        {
            throw new DomainException("The group must have at least one admin. Promote another member first, or delete the group.");
        }
    }

    private static string GenerateInviteCode() =>
        RandomNumberGenerator.GetString(InviteCodeAlphabet, InviteCodeLength);
}
