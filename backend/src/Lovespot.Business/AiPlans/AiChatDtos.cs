using FluentValidation;

namespace Lovespot.Business.AiPlans;

// Trợ lý chat AI (BR-AI-20..23).

// ---------- DTO ----------

/// <param name="Role">"user" hoặc "assistant".</param>
public sealed record ChatTurnRequest(string? Role, string? Content);

/// <param name="ConversationId">Member tiếp tục cuộc trò chuyện đã lưu; bỏ trống là cuộc trò chuyện mới (BR-AI-23).</param>
/// <param name="History">
/// Guest gửi lại vài tin trước (lưu trên trình duyệt) để trợ lý hiểu câu hỏi nối tiếp; Member bỏ qua, backend đọc lịch sử đã lưu.
/// </param>
public sealed record ChatRequest(string? Message, Guid? ConversationId = null, IReadOnlyList<ChatTurnRequest>? History = null);

/// <param name="ConversationId">Cuộc trò chuyện đã lưu (Member); null với Guest (BR-AI-23).</param>
/// <param name="InScope">false: câu từ chối cố định (BR-AI-21).</param>
/// <param name="Places">Địa điểm câu trả lời nhắc tới, để web hiện thẻ quán.</param>
/// <param name="GuestChatsRemaining">
/// Guest: số tin còn hỏi được hôm nay trước khi phải đăng nhập (BR-AI-22); Member không giới hạn nên null.
/// </param>
public sealed record ChatReplyDto(
    Guid? ConversationId, bool InScope, string Answer, IReadOnlyList<AiPlaceDto> Places, int? GuestChatsRemaining);

public sealed record ChatConversationDto(Guid Id, string Title, DateTime CreatedAt, DateTime? UpdatedAt);

/// <param name="Role">"user" hoặc "assistant".</param>
public sealed record ChatMessageDto(Guid Id, string Role, string Content, IReadOnlyList<AiPlaceDto> Places, DateTime CreatedAt);

public sealed record ChatConversationDetailDto(Guid Id, string Title, IReadOnlyList<ChatMessageDto> Messages);

// ---------- Quy tắc ----------

public static class ChatRules
{
    /// <summary>BR-AI-21: câu trả lời cố định khi ngoài phạm vi hoặc dữ liệu không có thông tin.</summary>
    public const string Refusal = "Xin lỗi, câu này không nằm trong dữ liệu của Lovespot hoặc ngoài khả năng của mình.";

    public const int MessageMax = 500;
    public const int TurnContentMax = 2000;

    /// <summary>Số tin trước gửi kèm cho AI để hiểu câu hỏi nối tiếp.</summary>
    public const int HistoryTurns = 10;

    /// <summary>Số địa điểm tối đa gửi cho AI mỗi câu hỏi.</summary>
    public const int Places = 30;

    /// <summary>Số tin tối đa trả về khi xem lại một cuộc trò chuyện.</summary>
    public const int ViewMessages = 200;

    public const int TitleMax = 200;
}

/// <summary>
/// Từ khóa của câu hỏi để chọn địa điểm liên quan: cụm 1–3 từ liền nhau, viết thường (ví dụ "quán cà phê yên tĩnh" →
/// "cà phê", "yên tĩnh"…), so khớp với tên tag và danh mục như sở thích (AiCandidateFilter.InterestNames).
/// </summary>
public static class ChatTerms
{
    private const int MaxTerms = 80;

    public static IReadOnlyList<string> Extract(string text)
    {
        var words = new List<string>();
        var current = new System.Text.StringBuilder();
        foreach (var ch in text.ToLowerInvariant())
        {
            if (char.IsLetterOrDigit(ch))
            {
                current.Append(ch);
            }
            else if (current.Length > 0)
            {
                words.Add(current.ToString());
                current.Clear();
            }
        }

        if (current.Length > 0)
        {
            words.Add(current.ToString());
        }

        var terms = new List<string>();
        for (var n = 1; n <= 3; n++)
        {
            for (var i = 0; i + n <= words.Count; i++)
            {
                terms.Add(string.Join(' ', words.Skip(i).Take(n)));
            }
        }

        return terms.Distinct().Take(MaxTerms).ToList();
    }
}

// ---------- Validation ----------

public sealed class ChatRequestValidator : AbstractValidator<ChatRequest>
{
    public ChatRequestValidator()
    {
        RuleFor(x => x.Message)
            .Must(m => !string.IsNullOrWhiteSpace(m) && m.Trim().Length <= ChatRules.MessageMax)
            .WithMessage($"Tin nhắn từ 1 đến {ChatRules.MessageMax} ký tự.");
        RuleFor(x => x.History)
            .Must(h => h is null || h.Count <= 2 * ChatRules.HistoryTurns)
            .WithMessage($"Lịch sử gửi kèm tối đa {2 * ChatRules.HistoryTurns} tin.");
        RuleForEach(x => x.History).ChildRules(t =>
        {
            t.RuleFor(x => x.Role)
                .Must(r => r is not null && (r.Equals("user", StringComparison.OrdinalIgnoreCase)
                                             || r.Equals("assistant", StringComparison.OrdinalIgnoreCase)))
                .WithMessage("role là user hoặc assistant.");
            t.RuleFor(x => x.Content)
                .Must(c => !string.IsNullOrWhiteSpace(c) && c.Length <= ChatRules.TurnContentMax)
                .WithMessage($"Nội dung tin từ 1 đến {ChatRules.TurnContentMax} ký tự.");
        });
    }
}
