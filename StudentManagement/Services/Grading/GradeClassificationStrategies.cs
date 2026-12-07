namespace StudentManagement.Services.Grading;

public class ExcellentGradeStrategy : IGradeClassificationStrategy
{
    public bool IsMatch(decimal grade) => grade >= 8.5m && grade <= 10.0m;
    public string Label => "Xuất sắc / Giỏi (A)";
    public string BadgeCssClass => "bg-success";
}

public class GoodGradeStrategy : IGradeClassificationStrategy
{
    public bool IsMatch(decimal grade) => grade >= 7.0m && grade < 8.5m;
    public string Label => "Khá (B)";
    public string BadgeCssClass => "bg-primary";
}

public class AverageGradeStrategy : IGradeClassificationStrategy
{
    public bool IsMatch(decimal grade) => grade >= 5.0m && grade < 7.0m;
    public string Label => "Trung bình (C)";
    public string BadgeCssClass => "bg-warning text-dark";
}

public class FailGradeStrategy : IGradeClassificationStrategy
{
    public bool IsMatch(decimal grade) => grade >= 0.0m && grade < 5.0m;
    public string Label => "Chưa đạt (F)";
    public string BadgeCssClass => "bg-danger";
}

/// <summary>
/// Bộ phân loại điểm phụ thuộc vào danh sách trừu tượng IEnumerable&lt;IGradeClassificationStrategy&gt; (DIP &amp; OCP).
/// </summary>
public class GradeClassifier : IGradeClassifier
{
    private readonly IEnumerable<IGradeClassificationStrategy> _strategies;

    public GradeClassifier(IEnumerable<IGradeClassificationStrategy> strategies)
    {
        _strategies = strategies;
    }

    public (string Label, string BadgeCssClass) Classify(decimal? grade)
    {
        if (!grade.HasValue)
        {
            return ("Chưa có điểm", "bg-secondary");
        }

        var matched = _strategies.FirstOrDefault(s => s.IsMatch(grade.Value));
        return matched != null
            ? (matched.Label, matched.BadgeCssClass)
            : ("Không xác định", "bg-dark");
    }
}
