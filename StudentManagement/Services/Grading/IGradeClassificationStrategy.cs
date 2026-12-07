namespace StudentManagement.Services.Grading;

/// <summary>
/// Áp dụng OCP (Open/Closed Principle):
/// Mỗi quy tắc xếp loại học lực là một Strategy độc lập.
/// Khi nhà trường thay đổi hoặc bổ sung mức xếp loại mới, chỉ cần thêm class mới
/// thực thi IGradeClassificationStrategy mà không phải sửa code của bộ phân loại.
/// </summary>
public interface IGradeClassificationStrategy
{
    bool IsMatch(decimal grade);
    string Label { get; }
    string BadgeCssClass { get; }
}

public interface IGradeClassifier
{
    (string Label, string BadgeCssClass) Classify(decimal? grade);
}
