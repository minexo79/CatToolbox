using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace CatToolBox.Infrastructure.Meetings;

/// <summary>Simplified to Traditional with the converter built into Windows (character by character).</summary>
public static partial class ChineseText
{
    private const uint TraditionalChinese = 0x04000000;

    public static string ToTraditional(string text)
    {
        if (string.IsNullOrEmpty(text))
            return "";
        var buffer = new char[text.Length * 2];
        var length = LCMapStringEx("zh-TW", TraditionalChinese, text, text.Length, buffer, buffer.Length, 0, 0, 0);
        return Fix(length > 0 ? new string(buffer, 0, length) : text);
    }

    private static string Fix(string text) => Regex.Replace(
        text.Replace("么", "麼").Replace("复杂", "複雜").Replace("重復", "重複").Replace("重复", "重複")
            .Replace("復雜", "複雜").Replace("干凈", "乾淨"),
        "(?<![皇王太])后|(?<![公英海鄰阿千])里(?![程長])",
        match => match.Value == "后" ? "後" : "裡");

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern int LCMapStringEx(string locale, uint flags, string source, int sourceLength,
        [Out] char[] destination, int destinationLength, nint version, nint reserved, nint sortHandle);
}
