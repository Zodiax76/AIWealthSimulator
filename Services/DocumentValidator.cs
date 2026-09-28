namespace AIWealthSimulator.Services;

/// <summary>
/// Checks an uploaded demo document before it is stored. The file type is decided from the file's first bytes (its
/// "magic number"), never from its name or what the browser claims, so a renamed .exe can't pass as a PDF.
/// </summary>
public static class DocumentValidator
{
    public const int MaxBytes = 2 * 1024 * 1024;

    public static (string? ContentType, string? Error) Check(string fileName, byte[] content)
    {
        if (content.Length == 0) return (null, "The file is empty.");
        if (content.Length > MaxBytes) return (null, "The file is larger than 2 MB. Please upload a smaller scan.");

        var extension = Path.GetExtension(fileName).ToLowerInvariant();
        var detected = Detect(content);
        if (detected is null) return (null, "Only PDF, JPG and PNG files can be uploaded.");

        var extensionFits = detected switch
        {
            "application/pdf" => extension == ".pdf",
            "image/jpeg" => extension is ".jpg" or ".jpeg",
            "image/png" => extension == ".png",
            _ => false,
        };
        return extensionFits ? (detected, null) : (null, "The file's name doesn't match its contents. Upload a genuine PDF, JPG or PNG.");
    }

    /// <summary>A safe display name: no folders, no control characters, at most 200 characters.</summary>
    public static string SafeFileName(string fileName)
    {
        var name = new string(Path.GetFileName(fileName).Where(c => !char.IsControl(c) && c is not ('"' or '<' or '>' or '|' or ':' or '*' or '?' or '\\' or '/')).ToArray()).Trim();
        if (name.Length == 0) name = "document";
        return name.Length <= 200 ? name : name[^200..];
    }

    private static string? Detect(byte[] b) =>
        b.Length >= 4 && b[0] == 0x25 && b[1] == 0x50 && b[2] == 0x44 && b[3] == 0x46 ? "application/pdf"          // %PDF
        : b.Length >= 3 && b[0] == 0xFF && b[1] == 0xD8 && b[2] == 0xFF ? "image/jpeg"
        : b.Length >= 8 && b[0] == 0x89 && b[1] == 0x50 && b[2] == 0x4E && b[3] == 0x47 && b[4] == 0x0D && b[5] == 0x0A && b[6] == 0x1A && b[7] == 0x0A ? "image/png"
        : null;
}

/// <summary>Dates in India (UTC+5:30, no daylight saving), so an 18th birthday counts from midnight in India.</summary>
public static class IndiaTime
{
    public static readonly TimeSpan Offset = TimeSpan.FromHours(5.5);
    public static DateTime Today(TimeProvider clock) => clock.GetUtcNow().ToOffset(Offset).Date;
}
