using System.Security.Claims;
using FastEndpoints;
using FluentValidation;
using SumHistory.Contracts;
using SumHistory.Data;

namespace SumHistory.Api;

public sealed class CreateSumForm
{
    public IFormFile? File { get; init; }
    public string? Column { get; init; }
    public string? Note { get; init; }
}

public sealed class CreateSumValidator : Validator<CreateSumForm>
{
    public CreateSumValidator()
    {
        RuleFor(r => r.File).Cascade(CascadeMode.Stop)
            .Must(f => f is { Length: > 0 }).WithMessage("Choose a non-empty .xlsx file.")
            .Must(f => Path.GetExtension(f!.FileName).Equals(UploadLimits.Extension, StringComparison.OrdinalIgnoreCase))
            .WithMessage(UploadLimits.WrongType)
            .Must(f => Path.GetFileName(f!.FileName).Length <= UploadLimits.MaxFileNameLength)
            .WithMessage($"The file name is too long. The limit is {UploadLimits.MaxFileNameLength} characters.");
        RuleFor(r => r.Column).NotEmpty().WithMessage("Enter a column letter.");
        RuleFor(r => r.Note).Must(n => n is null || n.Trim().Length <= UploadLimits.MaxNoteLength)
            .WithMessage($"The note is too long. The limit is {UploadLimits.MaxNoteLength} characters.");
    }
}

public sealed class CreateSum(ApplicationDbContext db, ILogger<CreateSum> logger)
    : Endpoint<CreateSumForm, SumResponse>
{
    public override void Configure()
    {
        Post("/sums");
        AllowFileUploads();
    }

    public override async Task HandleAsync(CreateSumForm request, CancellationToken ct)
    {
        var file = request.File!;
        // Larger requests never get here (see ApiPipeline); this catches files just over the limit.
        if (file.Length > UploadLimits.MaxFileBytes)
            ThrowError(UploadLimits.TooLarge, StatusCodes.Status413PayloadTooLarge);

        ColumnSum sum;
        try
        {
            await using var stream = file.OpenReadStream();
            sum = ColumnSummer.Sum(stream, request.Column!);
        }
        catch (InvalidUploadException ex)
        {
            logger.LogWarning(ex, "Upload rejected");
            ThrowError(ex.Message);
            return;
        }
        if (!double.IsFinite(sum.Total)) ThrowError("The total is too large to calculate.");

        var result = new SumResult
        {
            UserId = User.FindFirstValue(ClaimTypes.NameIdentifier)!,
            FileName = Path.GetFileName(file.FileName),
            Column = request.Column!.Trim().ToUpperInvariant(),
            Total = sum.Total,
            CellCount = sum.CellCount,
            Note = string.IsNullOrWhiteSpace(request.Note) ? null : request.Note.Trim(),
        };
        db.SumResults.Add(result);
        await db.SaveChangesAsync(ct);

        await Send.OkAsync(
            new SumResponse(
                result.Id, result.FileName, result.Column, result.Total, result.CellCount, result.Note, result.CreatedAt), ct);
    }
}
