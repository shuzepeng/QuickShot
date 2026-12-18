using System.IO;
using System.Text;

namespace QuickShot.Core;

/// <summary>保存命名模板：{date} {time} {datetime} {yyyy} {MM} {dd} {HH} {mm} {ss} {seq} {w} {h}</summary>
public static class NamingService
{
    public static string Render(string template, DateTime now, int seq, int width, int height)
    {
        var s = template
            .Replace("{date}", now.ToString("yyyyMMdd"))
            .Replace("{time}", now.ToString("HHmmss"))
            .Replace("{datetime}", now.ToString("yyyyMMdd_HHmmss"))
            .Replace("{yyyy}", now.ToString("yyyy"))
            .Replace("{MM}", now.ToString("MM"))
            .Replace("{dd}", now.ToString("dd"))
            .Replace("{HH}", now.ToString("HH"))
            .Replace("{mm}", now.ToString("mm"))
            .Replace("{ss}", now.ToString("ss"))
            .Replace("{seq}", seq.ToString("D3"))
            .Replace("{w}", width.ToString())
            .Replace("{h}", height.ToString());
        return Sanitize(s);
    }

    public static string Sanitize(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var sb = new StringBuilder(name.Length);
        foreach (var c in name) sb.Append(invalid.Contains(c) ? '_' : c);
        return sb.ToString().Trim();
    }

    /// <summary>在目录内为模板找下一个未占用的序号（从 1 起）。</summary>
    public static string NextFileName(string folder, string template, string ext, int width, int height)
    {
        var now = DateTime.Now;
        for (int seq = 1; seq <= 9999; seq++)
        {
            var name = Render(template, now, seq, width, height) + "." + ext.TrimStart('.');
            if (!File.Exists(Path.Combine(folder, name))) return name;
        }
        return Render(template, now, 0, width, height) + "_" + Guid.NewGuid().ToString("N")[..8] + "." + ext;
    }
}
