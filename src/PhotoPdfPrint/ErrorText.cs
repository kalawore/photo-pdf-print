namespace PhotoPdfPrint;

/// <summary>Turns exceptions (WinRT / file system / PDF) into short messages that can be shown to the user.</summary>
internal static class ErrorText
{
    public static string Describe(Exception ex)
    {
        string msg = ex.Message;
        if (string.IsNullOrWhiteSpace(msg)) msg = ex.GetType().Name;
        // WinRT errors often carry only an HRESULT with English text; add a friendly hint for corrupt input.
        if (ex is InvalidDataException || (ex.HResult != 0 && !(ex is IOException)))
            return "无法把该打印任务转换为图片 PDF（打印数据可能不完整，或页面过大）";
        return msg;
    }
}
