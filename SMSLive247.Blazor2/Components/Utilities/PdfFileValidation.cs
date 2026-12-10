using Microsoft.AspNetCore.Components.Forms;

namespace SMSLive247.Blazor.Components.Utilities;

public static class PdfFileValidation
{
    public const long MaxFileSize = 15 * 1024 * 1024;

    public static string? GetErrorMessage(IBrowserFile file, string description)
    {
        if (!Path.GetExtension(file.Name).Equals(".pdf", StringComparison.OrdinalIgnoreCase))
            return $"Upload {description} as a PDF file.";

        if (file.Size > MaxFileSize)
            return $"{description} must be 15 MB or smaller.";

        return null;
    }
}
