extern alias tools;

using tools::Lovespot.Tools;
using Kind = tools::Lovespot.Tools.ReviewSanitizer.Kind;

namespace Lovespot.UnitTests;

/// <summary>Làm sạch reviews.csv cho gói dữ liệu v2: bỏ author, che số điện thoại, email, URL; các cột khác giữ nguyên từng byte.</summary>
public class ReviewSanitizerTests
{
    private const string M = ReviewSanitizer.Mask;

    [Theory]
    [InlineData("Gọi 0903 123 456 đặt bàn")]
    [InlineData("Gọi 0903.123.456 đặt bàn")]
    [InlineData("Gọi 0903-123-456 đặt bàn")]
    [InlineData("Gọi 0903123456 đặt bàn")]
    [InlineData("Gọi +84 903 123 456 đặt bàn")]
    [InlineData("Gọi +84903123456 đặt bàn")]
    [InlineData("Gọi 0084 903 123 456 đặt bàn")]
    [InlineData("Gọi 028 3823 4567 đặt bàn")]
    [InlineData("Gọi 028.3823.4567 đặt bàn")]
    [InlineData("Gọi (028) 3823 4567 đặt bàn")]
    [InlineData("Gọi 1900 1234 đặt bàn")]
    [InlineData("Gọi 1800.6789.12 đặt bàn")]
    [InlineData("Gọi 0903 123 456.")]
    public void Vietnamese_phone_numbers_are_masked(string text)
    {
        var counts = new Dictionary<Kind, int>();
        var masked = ReviewSanitizer.MaskText(text, counts);
        Assert.DoesNotMatch(@"\d{3}", masked);
        Assert.Contains(M, masked);
        Assert.Equal(1, counts[Kind.Phone]);
    }

    [Theory]
    [InlineData("Giá 120.000đ một người, combo 1.200.000 đ")]
    [InlineData("Giá từ 100.000 - 200.000, khoảng 85k")]
    [InlineData("Đi ngày 2019-08-15, hoặc 15/08/2019")]
    [InlineData("Mở 07:00-22:00, Quận 10, Q.1, v.v.")]
    [InlineData("Đánh giá 9.5/10, 3.5 sao, bàn số 12")]
    [InlineData("Mã đơn 123456789 và 9031234567")]
    [InlineData("Ngon.Quán đẹp, ok.vn là chữ viết liền")]
    [InlineData("a12cb3e4-0123-4567-8901-234d567890af12bb")]
    [InlineData("0f5a18a3-3a60-5657-9a0f-55d4836bcb69")]
    public void Prices_dates_times_and_ordinary_text_are_not_masked(string text)
    {
        // "ok.vn" là tên miền hợp lệ nên bị che; các phần còn lại phải giữ nguyên.
        var masked = ReviewSanitizer.MaskText(text);
        Assert.Equal(text.Replace("ok.vn", M), masked);
    }

    [Theory]
    [InlineData("Liên hệ abc.def+1@gmail.com nhé", Kind.Email)]
    [InlineData("Xem https://foody.vn/ho-chi-minh/quan-a?x=1 nhé", Kind.Url)]
    [InlineData("Xem http://example.com nhé", Kind.Url)]
    [InlineData("Xem www.facebook.com/quanabc nhé", Kind.Url)]
    [InlineData("Xem facebook.com/quanabc nhé", Kind.Url)]
    [InlineData("Xem shopeefood.vn nhé", Kind.Url)]
    [InlineData("Xem bit.ly/abc123 nhé", Kind.Url)]
    [InlineData("Xem goo.gl/maps/xyz nhé", Kind.Url)]
    public void Emails_and_urls_are_masked(string text, Kind kind)
    {
        var counts = new Dictionary<Kind, int>();
        var masked = ReviewSanitizer.MaskText(text, counts);
        Assert.Matches(@"^(Liên hệ|Xem) \[đã ẩn\] nhé$", masked);
        Assert.Equal(1, counts[kind]);
        Assert.Equal(1, counts.Values.Sum());
    }

    [Theory]
    [InlineData("Xem https://foody.vn/quan-a.", $"Xem {M}.")]
    [InlineData("Xem (www.quan.vn), rất đẹp", $"Xem ({M}), rất đẹp")]
    [InlineData("Link: \"https://x.vn/a\"!", $"Link: \"{M}\"!")]
    [InlineData("Đến quan.com/abc, xong", $"Đến {M}, xong")]
    public void Url_stops_before_quotes_brackets_and_trailing_punctuation(string text, string expected) =>
        Assert.Equal(expected, ReviewSanitizer.MaskText(text));

    [Fact]
    public void Url_with_phone_inside_counts_once_as_url()
    {
        var counts = new Dictionary<Kind, int>();
        Assert.Equal($"Đặt tại {M}", ReviewSanitizer.MaskText("Đặt tại https://zalo.me/0903123456", counts));
        Assert.Equal(1, counts.Values.Sum());
    }

    [Theory]
    [InlineData("Gọi 0912345678-0987654321 nhé", $"Gọi {M}-{M} nhé", 2)]
    [InlineData("Zalo -0909123456 nha", $"Zalo -{M} nha", 1)]
    [InlineData("SĐT:0903123456,028 3823 4567", $"SĐT:{M},{M}", 2)]
    public void Phones_next_to_dashes_and_punctuation_are_masked(string text, string expected, int count)
    {
        var counts = new Dictionary<Kind, int>();
        Assert.Equal(expected, ReviewSanitizer.MaskText(text, counts));
        Assert.Equal(count, counts[Kind.Phone]);
    }

    [Theory]
    [InlineData("a12cb3e4-1800-4567-8901-234d567890af")]
    [InlineData("b0ad9510-6d6a-5e2a-1900-1d22d0af11f1")]
    public void Uuid_groups_are_not_phones(string uuid) => Assert.Equal(uuid, ReviewSanitizer.MaskText(uuid));

    // ---------- Gói v3: Instagram, số tài khoản ngân hàng ----------

    [Theory]
    [InlineData("Check my instagram: minhhien2512345 nhé", $"Check my instagram: {M} nhé")]
    [InlineData("ig: abc.xyz_1 nha", $"ig: {M} nha")]
    [InlineData("IG - quan.ngon.sg.", $"IG - {M}.")]
    [InlineData("Insta:@quan_ngon", $"Insta:{M}")]
    [InlineData("Follow @quan_ngon_sg nhé", $"Follow {M} nhé")]
    [InlineData("Xem https://www.instagram.com/quan.ngon/ nhé", $"Xem {M} nhé")]
    [InlineData("Xem instagram.com/quanngon nhé", $"Xem {M} nhé")]
    [InlineData("Xem instagr.am/quanngon", $"Xem {M}")]
    public void Instagram_handles_and_links_are_masked(string text, string expected)
    {
        var counts = new Dictionary<Kind, int>();
        Assert.Equal(expected, ReviewSanitizer.MaskText(text, counts));
        Assert.Equal(1, counts[Kind.Instagram]);
        Assert.Equal(1, counts.Values.Sum());
    }

    [Theory]
    [InlineData("Quán có instagram của quán rất đẹp")]
    [InlineData("Ảnh ig post nhiều, chụp up insta xinh")]
    [InlineData("Gặp nhau @ Quận 1 lúc 7h")]
    [InlineData("Instagram đẹp, IG xịn")]
    [InlineData("Combo 2 người 199k@quán")]
    public void Instagram_words_without_handles_are_not_masked(string text) =>
        Assert.Equal(text, ReviewSanitizer.MaskText(text));

    [Fact]
    public void Email_is_masked_as_email_not_instagram()
    {
        var counts = new Dictionary<Kind, int>();
        Assert.Equal($"Gửi {M} nhé", ReviewSanitizer.MaskText("Gửi quan.ngon@gmail.com nhé", counts));
        Assert.Equal((1, 0), (counts[Kind.Email], counts.GetValueOrDefault(Kind.Instagram)));
    }

    [Theory]
    [InlineData("STK: 0123456789012 Vietcombank", $"STK: {M} Vietcombank")]
    [InlineData("💲nam á bank: 910000123456789", $"💲nam á bank: {M}")]
    [InlineData("chuyển khoản vào tk 1903 1234 5678 90 nhé", $"chuyển khoản vào tk {M} nhé")]
    [InlineData("19031234567890 - Techcombank chủ TK Nguyễn", $"{M} - Techcombank chủ TK Nguyễn")]
    [InlineData("Số tài khoản: 123-456-789-0.", $"Số tài khoản: {M}.")]
    [InlineData("MB 0350101234567 chi nhánh HCM", $"MB {M} chi nhánh HCM")]
    [InlineData("ACB:12345678", $"ACB:{M}")]
    public void Bank_account_numbers_near_keywords_are_masked(string text, string expected)
    {
        var counts = new Dictionary<Kind, int>();
        Assert.Equal(expected, ReviewSanitizer.MaskText(text, counts));
        Assert.Equal(1, counts[Kind.BankAccount]);
        Assert.Equal(1, counts.Values.Sum());
    }

    [Theory]
    [InlineData("Chuyển khoản 12.500.000đ cho cả bàn")]
    [InlineData("Thanh toán tk 1.250.000 rồi")]
    [InlineData("Đặt cọc qua tk ngày 15-08-2019 lúc 19:30")]
    [InlineData("stk 1234567 sai")]
    [InlineData("Mã đơn 12345678901 giao nhanh")]
    [InlineData("Ngân hàng gần quán, gửi xe 5.000đ, bàn số 12345678 ở xa từ khóa quá bốn mươi ký tự nên không tính là số tài khoản")]
    [InlineData("Bank 2019-08-15 và 20/11/2023")]
    public void Prices_dates_and_numbers_without_keywords_are_not_bank_accounts(string text) =>
        Assert.Equal(text, ReviewSanitizer.MaskText(text));

    [Fact]
    public void Phone_after_bank_keyword_counts_once_as_phone()
    {
        var counts = new Dictionary<Kind, int>();
        Assert.Equal($"ck qua momo {M} nhé", ReviewSanitizer.MaskText("ck qua momo 0903 123 456 nhé", counts));
        Assert.Equal((1, 0), (counts[Kind.Phone], counts.GetValueOrDefault(Kind.BankAccount)));
    }

    [Fact]
    public void Uuid_near_bank_keyword_is_not_masked()
    {
        const string text = "bank b0ad9510-6d6a-5e2a-9eaa-1d22d0af11f1 và 12345678-1234-1234-1234-123456789012";
        Assert.Equal(text, ReviewSanitizer.MaskText(text));
    }

    [Fact]
    public void Mask_text_does_not_match_any_pattern() =>
        Assert.All(ReviewSanitizer.Patterns, p => Assert.DoesNotMatch(p.Regex, M));

    private const string Header = "review_id,venue_id,author,rating,review_text,source\n";

    [Fact]
    public void Author_column_removed_other_columns_byte_identical_and_rows_kept()
    {
        var csv = "﻿" + Header
            + "r1,v1,Nguyễn A,9.0,\"Ngon, gọi 0903 123 456\",Foody Vietnam\n"
            + "r2,v2,,8.5,Không có gì để che,\"Foody, Vietnam\"\n"
            + "r3,v3,\"Trần \"\"B\"\"\",7.0,\"Dòng 1\nDòng 2 email a@b.com\",Foody Vietnam\r\n"
            + "r4,v4,C,10,\"Trích \"\"https://x.vn\"\" xong\",Foody Vietnam";

        var (output, report) = ReviewSanitizer.Sanitize(csv);

        Assert.Equal(
            "﻿" + "review_id,venue_id,rating,review_text,source\n"
            + $"r1,v1,9.0,\"Ngon, gọi {M}\",Foody Vietnam\n"
            + "r2,v2,8.5,Không có gì để che,\"Foody, Vietnam\"\n"
            + $"r3,v3,7.0,\"Dòng 1\nDòng 2 email {M}\",Foody Vietnam\r\n"
            + $"r4,v4,10,\"Trích \"\"{M}\"\" xong\",Foody Vietnam",
            output);
        Assert.Equal(4, report.Rows);
        Assert.True(report.AuthorRemoved);
        Assert.Equal(3, report.ReviewsChanged);
        Assert.Equal((1, 1, 1), (report.Masked[Kind.Phone], report.Masked[Kind.Email], report.Masked[Kind.Url]));
        Assert.All(report.RemainingInFile.Values, v => Assert.Equal(0, v));
    }

    [Fact]
    public void Unchanged_file_without_author_is_byte_identical()
    {
        var csv = "review_id,venue_id,review_text\nr1,v1,Ngon\nr2,v2,\"Rẻ, đẹp\"\n";
        var (output, report) = ReviewSanitizer.Sanitize(csv);
        Assert.Equal(csv, output);
        Assert.False(report.AuthorRemoved);
        Assert.Equal(0, report.ReviewsChanged);
    }

    [Fact]
    public void Pattern_outside_review_text_is_reported_as_remaining()
    {
        var (_, report) = ReviewSanitizer.Sanitize("review_id,review_text,source\nr1,Ngon,www.foody.vn\n");
        Assert.Equal(1, report.RemainingInFile[Kind.Url]);
    }

    [Theory]
    [InlineData("review_id,text\nr1,a\n", "review_text")]
    [InlineData("review_id,review_text\nr1,a,b\n", "Dòng 2")]
    [InlineData("review_id,review_text\nr1,\"a\n", "nháy kép")]
    public void Malformed_file_is_rejected(string csv, string message) =>
        Assert.Contains(message, Assert.Throws<FormatException>(() => ReviewSanitizer.Sanitize(csv)).Message);
}
