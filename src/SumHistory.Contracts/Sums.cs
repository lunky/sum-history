namespace SumHistory.Contracts;

public static class UploadLimits
{
    public const long MaxFileBytes = 10 * 1024 * 1024;
    public const int MaxFileNameLength = 255;
    public const int MaxNoteLength = 200;
    public const string Extension = ".xlsx";

    public const string TooLarge = "That file is too large. The limit is 10 MB.";
    public const string WrongType = "Only .xlsx files are supported.";
}

public sealed record SumResponse(
    Guid Id, string FileName, string Column, double Total, int CellCount, string? Note, DateTimeOffset CreatedAt);

public sealed record AdminSumResponse(
    Guid Id, string UserEmail, string FileName, string Column, double Total, int CellCount, string? Note,
    DateTimeOffset CreatedAt);
