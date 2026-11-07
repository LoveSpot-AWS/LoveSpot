namespace Lovespot.DataAccess.Entities;

// Module Relationships (UC-MAT): blocks, swipes, matches, couples, connections, follows (ERD bản 12).

/// <summary>Bảng blocks, khóa ghép (blocker_id, blocked_id) (BR-MAT-10, BR-MAT-11, BR-MAT-24).</summary>
public class Block
{
    public Guid BlockerId { get; set; }
    public Guid BlockedId { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public enum SwipeAction
{
    Like,
    Skip,
}

/// <summary>Bảng swipes: mỗi chiều một dòng; mỗi người quẹt một người một lần (BR-MAT-02).</summary>
public class Swipe : Entity
{
    public Guid FromUserId { get; set; }
    public Guid ToUserId { get; set; }
    public SwipeAction Action { get; set; }
}

public enum MatchStatus
{
    Active,
    Unmatched,
}

/// <summary>Bảng matches: user1_id &lt; user2_id, mỗi cặp một match (BR-MAT-03).</summary>
public class Match : Entity
{
    public Guid User1Id { get; set; }
    public Guid User2Id { get; set; }
    public MatchStatus Status { get; set; } = MatchStatus.Active;
    public DateTime? UnmatchedAt { get; set; }
}

public enum CoupleStatus
{
    Pending,
    Active,
    Declined,
    Cancelled,
    Ended,
}

public enum CoupleEndReason
{
    UserEnded,
    Blocked,
    AccountDeleted,
    Banned,
    Unmatched,
    Superseded,
}

/// <summary>
/// Bảng couples: mỗi lần mời là một dòng (Bàn giao: quyết định "Couple"). Tối đa một lời mời pending mỗi cặp
/// (BR-MAT-13) và tối đa một Couple active mỗi người (BR-MAT-12); cả hai ràng buộc nằm trong migration Relationships.
/// </summary>
public class Couple : Entity
{
    public Guid User1Id { get; set; }
    public Guid User2Id { get; set; }
    public Guid RequestedBy { get; set; }
    public CoupleStatus Status { get; set; } = CoupleStatus.Pending;

    /// <summary>BR-MAT-05: mỗi người tự bật công khai phần của mình; Couple chỉ hiện trên hồ sơ khi cả hai cùng bật.</summary>
    public bool User1Public { get; set; }

    /// <summary>BR-MAT-05, xem <see cref="User1Public"/>.</summary>
    public bool User2Public { get; set; }

    public DateTime? StartedAt { get; set; }
    public DateTime? EndedAt { get; set; }
    public Guid? EndedBy { get; set; }
    public CoupleEndReason? EndReason { get; set; }
}

public enum ConnectionStatus
{
    Pending,
    Accepted,
    Declined,
    Cancelled,
    Removed,
}

/// <summary>
/// Bảng connections: mỗi lời mời là một dòng; mỗi cặp tối đa một dòng pending hoặc accepted
/// (Bàn giao: quyết định "Kết nối"; BR-MAT-07, BR-MAT-21, BR-MAT-22).
/// </summary>
public class Connection : Entity
{
    public Guid RequesterId { get; set; }
    public Guid AddresseeId { get; set; }
    public ConnectionStatus Status { get; set; } = ConnectionStatus.Pending;
    public DateTime? RespondedAt { get; set; }
    public DateTime? EndedAt { get; set; }
    public Guid? EndedBy { get; set; }
}

/// <summary>Bảng follows: theo dõi đúng một người dùng hoặc một trang Shop (BR-MAT-08).</summary>
public class Follow : Entity
{
    public Guid FollowerId { get; set; }
    public Guid? FollowingUserId { get; set; }
    public Guid? FollowingShopId { get; set; }
}
