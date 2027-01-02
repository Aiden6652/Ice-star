// [R328] 24 个 shader / 72 个精确 HLSLcc Metal MSL（精确 RDEF 重建，gzip 内嵌，跨模组按名匹配）
using System; using System.Collections.Generic; using System.IO; using System.IO.Compression; using System.Text;
namespace IceInEx {
  public static class ShaderMslData {
    private const string B64 =
      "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" +
      "vUs35BTxo2DS/wcViRMUsVQCAA==";

    private static Dictionary<string, byte[]> _map;
    public static Dictionary<string, byte[]> Map {
      get {
        if (_map != null) return _map;
        var map = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        byte[] gz = Convert.FromBase64String(B64);
        byte[] raw;
        using (var ms = new MemoryStream(gz))
        using (var gs = new GZipStream(ms, CompressionMode.Decompress))
        using (var outMs = new MemoryStream()) { gs.CopyTo(outMs); raw = outMs.ToArray(); }
        int p = 0;
        int count = BitConverter.ToInt32(raw, p); p += 4;
        for (int i = 0; i < count; i++) {
          int nl = BitConverter.ToInt32(raw, p); p += 4;
          string key = Encoding.ASCII.GetString(raw, p, nl); p += nl;
          int sub = BitConverter.ToInt32(raw, p); p += 4;
          int ml = BitConverter.ToInt32(raw, p); p += 4;
          byte[] msl = new byte[ml]; Buffer.BlockCopy(raw, p, msl, 0, ml); p += ml;
          map[key] = msl;
        }
        _map = map;
        return map;
      }
    }
    public static byte[] Get(string shaderName, int subIndex) {
      byte[] v;
      string safe = System.Text.RegularExpressions.Regex.Replace(shaderName, @"[^A-Za-z0-9_]+", "_").Trim('_');
      return Map.TryGetValue(safe + "_sub" + subIndex, out v) ? v : null;
    }
  }
}
