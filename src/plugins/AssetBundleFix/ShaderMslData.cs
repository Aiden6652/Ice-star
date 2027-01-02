// [R329] 24 个 shader / 72 个精确 HLSLcc Metal MSL（Unity 2020.3 单一 VGlobals/FGlobals 布局，gzip 内嵌）
using System; using System.Collections.Generic; using System.IO; using System.IO.Compression; using System.Text;
namespace IceInEx {
  public static class ShaderMslData {
    private const string B64 =
      "H4sIAEkiOWsC/+1dzY8bR3ZX1vbKngWyySILJFgjaWcDgy1x6K7+ZFuaUSTZIzuwLEEzHq9jCATJ6ZEYc8hZfiw/vD7lnFMOOeYQ" +
      "YC855JYglxwC7G2TY7AIkL8g/0OQquqP+uxmc4aUOJxHQCOyur676r3fq/fqvU9u3LjxLv73cDwc9c8aH/XHrW70oD84iQafdXpR" +
      "YzhuWfjxjXdu3rjx006v3R2fRMbds2jU7DaGo5Nup7W/I6ePouloPIj2d8bDTu+F0WueRcPzZjsy6OM7O7jAqfFepdH45P7xx42D" +
      "x/cbDXPnpyfRKW7QOD1rVprVVrVtGpVK0zRuGZWWadw2Km0TZ4p6J53TnZ3haDBuj4zjR91+q9kdNo5m59HOtzsG/px2+82RO3WN" +
      "ca8zmjWetP4qao+O+l/2B92TO1wOo3HePPFdJaluKUmhryQhZKtpdl1Nc9UWkK82gQJNG6Hahm2pbdi22obtqm3YntqGHWjaqKtt" +
      "OJbahmOrbTiO2objqW04vqaNutqGa6ltuEhtw3WENrLX/7g5GnSmx0+VAp7mBXrkBX6H12e6vh6Puo3jaIDX86c9YXkZT58cfnr0" +
      "6ZPPLePrr43mCDfSGo+iimUaz58bXMW2cfTxzx4+efLsIyknSnKS5pTWnoxHfHNSJeNhNKhkKaQeYSRnuJqn/WFn1On3SPbz9DvJ" +
      "R5r7BW1DbM6YdpsjnPK42elVaG3tfm84avakTfZ+9pNU3RqfnuK+0D5UaSl+xoxO7xzXjPPhil5EjQ7pgpkMTGy9Px7hrMIwxg3S" +
      "JUuThuK0uEwtm4jadGbsxW0KiXHupLosR/YCazP8wVQmHVdNQze+Rs/lWgiZKixiPa8qTU3xp5pWYi5dpa2pco4/+VWm324XD88R" +
      "hodYwZzJSXeVNC9IP4gsN5mStGJ+KpC5TC02Vws/+rSWZF0I26C4RoercYI/co2DCLOzXrZIv9tZwDDR7+Dn9kYxTFxBD+c3fvbZ" +
      "UePZx4/vP2082XknrYFLNL61qgaqGnbVcKqGWzW8quFXjeC7tCZKFqLp+YARiHGnR+jHqDGIzprnjf7Xz/F8c3XeSQncQS67puRX" +
      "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";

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
