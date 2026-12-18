namespace SGE.API.Services.FileStorage;

public static class AttachmentBatchLimits
{
    public const long RequestBytes = 80 * 1024 * 1024;
    public const long FilesBytes = 70 * 1024 * 1024;

    public static void Validate(IEnumerable<IFormFile> files)
    {
        if (files.Sum(file => file.Length) > FilesBytes)
            throw new ArgumentException("Os anexos devem somar no maximo 70 MB por envio (10 MB por arquivo).");
    }
}
