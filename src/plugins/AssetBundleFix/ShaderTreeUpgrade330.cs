// [R330] 模组 AB（Unity 2020.3.22f1）Shader 对象树 → 真机引擎（Unity 2022.3.44f1）升代
//
// 背景：真机 UnityFramework / resources.assets / globalgamemanagers 均为 2022.3.44f1，
// 模组 AB 内嵌 TypeTree 是 2020.3.22f1。2022.3 运行时只从
// SerializedProgram.m_PlayerSubPrograms 创建 Metal GpuProgram，旧版只有
// m_SubPrograms，因此 R322~R329 转换好的 72 个 Metal GpuProgram 根本不被读取，
// 真机持续 144 次 "Failed to load GpuProgram from binary shader data"。
//
// 本升代不删除/替换任何旧字段，只按官方 2022.3.44f1 Shader TypeTree 追加新字段：
//   stageCounts / m_KeywordNames / m_KeywordFlags / m_CustomEditorForRenderPipelines
//   m_PlayerSubPrograms / m_ParameterBlobIndices / m_SerializedKeywordStateMask
// 并把已精确转换的 Metal GpuProgram 逐条注册进 m_PlayerSubPrograms。
// 零伪造、零跳过、零回退映射，非 shader 对象与 .resS/.resource 一个字节不动。
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace IceInEx
{
    internal static class ShaderTypeTree2022
    {
        private const string B64 =
        "H4sIAKsqOWsC/4VdB3wURR+9ZGdLQq8KSBGxUKRXpZcA0juKCEdyCQdJLtxd6FJEEUUUBfywgSAKSBFRVJogWGliQVEE7CKC2EVA" +
        "+Xbv5sgtu/ue3+8zd/e/3Xnvzex/Zv7zEsun+Xx9030+xRf/Rzf/f9H8J/Zmhu/SPynm/4qbP8vJeIr12QwjKZ7qq2z+rCzjqdZn" +
        "7ZPjiq+G+bOW+X/hi7eX4rPHa5s/68dex79jj6f4mpg/O8v7qw58qb5+5s9sGdccccU3zvw5UcZ1R1zY8Mda3pkcV23403z2f6z4" +
        "DInfuj7dcX/Npl8xR1y3tV88pl9y3LC1X0LqlBxP1q+kIx5vf4G8fynSfmnSfhnSflmX9i39l8n7lyPtl3fob2+/gkN/I8YvoX9F" +
        "x/3TbPe/wsEv3Xb/Kx340238Krnws65fL6+v7MCn+TaZP3fJeBWX+B7z50EZv8ojfkzGq3rET8l4NY/4ORmv7hI3TEI1U+L61HDp" +
        "H0vfBjJ+tSNu2PSt6dA3zabvNQ790mz61nLE9dj1bVLi11/rwJ8aG18ZEt91Ls9/Mr7rHeNL2PDd4Li/8A1IKRpftR33V2Pt58j2" +
        "67g8/8nt13W0r9var3dZ+6lmvCCp/Rtd9Lfany7br0/GfwPrQzD+Gzr4p/vmy/at3NDIES/mW2zGl6TE+62xR3yljDfxiG+Q8aYe" +
        "8c0y3swjvkvGm3vE98p4C4/4xzLe0iN+VMZbecS/l/GbPOJnZPxmj/hZGW/tEU9NjcfbeMSLy3hbj3hFGW/nEa8h4+094nVkvINL" +
        "/rXGX9PU+PjqSMZfJzL+OruMv8UpRfmhi0v77c22O8v2M0j7XR1xe/vdXNrvn1r0/HV3XF8slh+HyPZvccSL29rv4ciPJWzt93Tk" +
        "vxK2/NjLES8Wu354avz63i76JM9PfRz5xfBlmddOlvj7uuiXvH7p56JfMr/+Dn7FbPwGuOBP5jfQZX64y8S2VOIb5NL+KjO2W8YH" +
        "u/SPNf/tk/oMcRnfFr+D8vqhpP9uJf13G+m/YS7rCwv/Idn+7QT/cIL/DoJ/BME/kuD3e+A/LtsfRfBnEvxZBH+A4M8m+HM88J+W" +
        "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" +
        "P5DgH0TwDyb4hxD8Qwn+Wz3wT5b4byP4hxH8txP8wwn+Owj+ER74p0r8Iwl+P8E/iuDPJPizCP6AC37b+T95PnPI8zmaPJ9Bl+fT" +
        "un6aiF8/xqFPPD5bxse6xBeYgRVS/1yX59vKyWtkPI/wy3fRP5lfyNF+cdvfNylwXF/C9vdNxjniJW3thx36lrK1H3HoV8qmb9Sl" +
        "/632h8v2C0n740n7E0j7Ez36d4Psv0ku/Wedz7wi4tdZf0fFfj5jxP7+1w55/RTH9YZvvxk4Lvt3qoNfWuzv65yU8Ttdxkcy/2lW" +
        "fKd9fCTzn35Z+6oZPyuK+n+Gy/ix8JdQ49fPdBk/lcxYPVWe/7uMHwt/Ij7Lgc/ef3c79LP33z2O9kv5Wqhx/FZotiNe2tfdjPdR" +
        "4/1zr0d8sIzPccTj+Wm45H+fC3+LX1Dyu9+FfzK/uQ5+JW38HnDcv6RvchK/eS7tW/hnSvwPesQflfGHHO0X9600Y7sl/vke/XdQ" +
        "xh8mz98jjv61998Cl/47LvlZf7twoeP+pWPXn5H6L3LpPyt+XsYf9Ygrmvz9f4/+Xy+f/8Ue8VJaPP6YQ7+4PhW0OP/HiT5PEH2e" +
        "dNGnllakz1NEnyVEn6VEn6eJPss84k2lPss99Gkn9XmG6LOC6POsiz59kvR5juizkuizyiM+Uuqz2iVu5f+Q5P88GT9rPPSZJvVZ" +
        "S/RZR/Ljehd95kl9rHn0BQ9+CX02EH1eJONno0v+tPg9Ifm9RPi9TPp/02X3TzXj67Si+esV0v+vuuBPfn5fc1xfxoZvswNfWRu+" +
        "LY77l7U9v1sd9y9nw7fNcX05m/7bPeIJ/V93iSc/vzs84onnd6djfJW25f83iD67iD67XfRJzv9vEn3eIvq8TfR5h+jzrkc88fy+" +
        "56HPNjl+9hB99hJ99rnoszdpfO8n+hwg+rxP9DnoET8i4x+4xC3+JyT/Dx34ytt//9/Bv4L99/8d969gGx+HHPevaOP/ieP6ijb+" +
        "n3rEE/wPu8STx8dnHvHE+PjcMT7i+pyV+hwh+nxB9Dnqok9yfjlG9DlO9PmS6PMV0edrj3giv3zj8vxY9zd0+fv/HvNrKT1+/Xce" +
        "82dVXf7+P5lffiDz5wkyf/5I5s+TZP78icyfpzzmz+aS32nC72fC74wLv456Eb9fCL9fCb/fPOJ9ZP/+7sFvhOT3B+H3J+H3lwu/" +
        "MZKf9bfd/3bBZ+1vp0h8Zz3wz5Lxf1z2V/PM2EI9fv9zLvUBi99qye882b9fIPv3f13qb+N8RfPDf6T+dtFxf3v97dJ/ECApvl0v" +
        "un+K4uyf5PpAquLcvybvjxXH9aVs+CyfsVt+SOBTFWf/JO+PNZf2k/tHd4kn748NR/vx/jss+y9Nwf2XruD+K6bg/iuukPN/xZn/" +
        "bOf/Lv23Sd4/9vv/inN8Wvv/M5JfaRd+yeu/MgquP5Z18LfXH8spzucneX4vrzjrD8n5p4LiXp9J5J+KHvFEfr3CJZ48f13pEU/M" +
        "75Uc+qfb9g+ViT5ViD5XueiTPL9XJfpUI/pUJ/rUIPpc7RFPzO81PfRJ7P+vIfrUIvpc66JP8v7/OqLP9USfGzziif1/bZd48v6/" +
        "Dhk/dT30Sez/6xF9blSc9btkfeq76JO8fmngwS+hT0OiTyMyfhorzvPT5P1/E8KvKen/Zsrl+//itv1/c9L/LRT39Ufi+W2p4PVH" +
        "KwXXJ25ScP3uZgXXJ1oreH3VRsHrx7YKrt+1U3D9rr3ivr5O5P8ORJ+ORJ9OCq7/dib6dCH6ZBB9uhJ9uim4ftfdQ5/E/v8Wok8P" +
        "ok9PF32S9/+9iD69iT59iD59PeKJ/X8/xb1+ltj/91dw/WOAgusfAxVcHxqk4PrHYAXXP4YouP4xVMH1oVsVXB+6TXGvDyX2/8OI" +
        "PrcTfYYruL54B9FnBNFnJNHHT/QZpeD6YqbH+jWx/8/ymF8T+/+Ax/yZ2P9nk/klh8yfo8n8GSTz5xgyf44l82eux/yZ2P/nEX75" +
        "hF/IhV/y/r+A8BtH+IU94on9f8SDX2L/HyX8Cgm/8S78kvf/Ezz2R4n9/0QP/In9/yTFfX+fasi//0/2h1Mc+O37w6ku+8Pk/e2d" +
        "irt/oLpsf5qC/QPTCb4ZZP86U8H+gbsU7B+YpWD/wN0K9g/co2D/wGwF14fuVbB/YI6C/QP3Kdg/cL+C/QNzFewfeEDB/oF5CvYP" +
        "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" +
        "yyXO/0n7D5H255P2H/Zof4nk/whpfwFpfyFpf5FL+wtE/L8bH/v7/y7tt0+N/3fXY3//n4yvxS7PTzK+x1zGV//UovXF4y71B0uf" +
        "Iany/N/A/oYnHfrY/Q1POfiXtOmzxBGPtz9ctr+UtP80aX8ZaX+5I67a+ucZR/uarX9WOOK6/fzfETfs5/8uz29y/6x0GR/J/bOK" +
        "jI/VDn3s4+N5B/9iNn3WOOJptv5ZS9pfR9pfT9p/waV/rOs3CPn7/w79UmP5ea18vl904FNs+DY61l/Chu8lx/1FjH+if1523F+1" +
        "//6/g79m//1/Bz/Nxv9VRzzOb6vk9xrht9mR/+38trjwW5xS1P5WF32T8/c20v52B397+687+Akb/x0u/K3290j+O0n7b5D2d5H2" +
        "d3u0f1S2/yZp/y3S/tuk/Xc8+v+UbP9d0v57ZHzvcen/80bR+N7rMr4t/hXT5Pm/S35Mbn+/g79ua/+Ag59u4/++y/NvtV9Ftn+Q" +
        "tP8Baf9D0v5HHvpXk+1/TPQ/RPT/xEX/dmlJ5/8e+ufI9g8T/p8R/p8T/kc89J8o2/+CtH+UtH+MtH/cRX9rfTs3Tf79f0d+S4n1" +
        "zyqJ7ysHvlT73/93XK/Y//6/o38U2/nKt454vP2Nsv3vSPvfO8aHvf0fXNpPPj864bi/sN3/Rwc/1Xb/k477qzZ+P3nw2yL5nSL8" +
        "ThN+PxN+Zwi/Xwi/Xwm/3zz47ZP8fif8/iD8/iT8/iL8/ib8zhJ+/3jw+1LyO0f4nSfPxwUXfsnrh3892j8j2/+PtH+RtG8uR+Hz" +
        "mZLm3n5i/kxNw+0rabh94dL++bSi+oqa5szvsfpXuvz7/7E8NsMWt86vy6TH6xe6I54S239UTpfn/wR/WppzfrKd/7vgT95/FEtz" +
        "js/k/UfxNLz+LZGG178l0/D6t1Sac33UOD2+/7BwlE5zjv9kfcs49FNt+pZ10deaX9qnx9std1n/DxjtzwqEfR39kYAvEg0H83N8" +
        "eSN6+/MCvg7hsH+SL5gf9UWCkwO+zNH+sC/LH/X7BgTCQX+u+VmWvDhvRF9/OBLIygiF85KifcOhgkA4GgxErG+Yb7rnZ4d84wOZ" +
        "0VBYfhJxfn2SGeociGSGgwXRYCjffNchauIaVRiN3WfgpIKArzA/EszJD2TVsNDljcjI9edEfNm5IX80dnH2YH9uYWBYw+HJ7xrZ" +
        "3jW2vWsyPAnHwMDEaGE4YIOTLT+Mv/EX5kZjEplwAhM7B/PMFwMKR8XVSKZ06cOYRJFIwMbX/MD8vEtW0NSjsylsN39ktM/6V6PG" +
        "LX2DuudHW/pGTTJZW0TiLxolXjROvGiSeNE08aJZ4kXzxIsWiRctEy9aXbph0a0v3bvRpZs3unT3Rpdu36iZpVzfXH802+xtk4C/" +
        "QA6Y7vlZwUyTYYE/GPZlB8MRc+AEMkP5WY4BMyDqj1rixX9eHu0/sGNuID8rHgxHY28aOr6VYfV2rPd8kXBm7Eu+8f5cX77VL1mB" +
        "SPy6S7EOuQWj/UWfx9+Osl72KUj8jH+YGcrt5Y+MTbTcKPGiceJFk8SLpokXzRIvmidetPCNCoVyzXcDAgX+sEkkjmZyp9xggW/y" +
        "QBOGb/KQcNAkmFmYm2s9dKZQkUB4vD8aHB/whbKzI4Fohj/2pMTfDMoPRiM+vwVxYCgGMEmRaCA/M5hrMolcelVgja5sfzDXNznD" +
        "+ndmKC8pnBEOWc914m1Hf+bYxLv+AX9W7P7yfQxm8gf9A9m+7FCO2T/hqPWii0nM/NE5YD6U5uNyeUcNjj3v8Z4yv9YplGtymuib" +
        "5Jvsm2B90CuUFfDlFBSaz1tO2J/XvXPyo+jP6RUbXwOtBzxq/StvRM8+nX25wZzR0XiuktddJon81Fdg/hxsPsaBifFnVH5+2UOa" +
        "+HbeiI65oVHmQDa/Hktp4Y7B/KxOo/35+YFcq+1LL+PckqK+AbEHNhIqDGcGTKjhnICVjAbE3sdJ9AhMmhAKZyWeE+sJb9Tc+k7s" +
        "Xt384awJ/nBgYDCWLrpeUiSW8RzMTHjmSI9a+SaWfovexAWPfRTxJb2x4kWPakyQxM9Yqh9gZXkzv8XSWS+/mXMnypskvZE36R+a" +
        "0ClUGEu+iXQZ/2ryO/ndAf68gtxAONFWLzN5BuOfZVmCF2ZnBxJo428sVeN928l8KKL+/Gj884jP/j6WQcKFmVF5ddKbRNOxTySx" +
        "uBS9Anmj4jrFWRW9l1/rHjHvEDXF7tTRgUAis749qMNg2WzilWyzTziYE8z35yb4SvomvPiLou9G4h/4Rpl37RuypjJrDDVvemlI" +
        "9A+MKwyGA3mB/GgknnQnmcnTdRBfHkseFHJMxwadxSgvL5RvGzFFt5FDNJZ7Y0+U9fxkhP05FobYm66BkHldeFLsTTczecVedA7l" +
        "+YP5sZf9/ZMGhv2Z8Q40Z7PuMQGt94P9ZjOxMWN+bOLMDGQVhi2hnF8YFAkUTbDWgJLvJD7rXaTobXz+N6kVRqKhvPiEKi/I8Ofm" +
        "jjKzm3zbOVBg5mErjdmm4rjcl4KTfNnhUJ4vGrrsnub6pr/1jXDfYEHAzNq2e8Avmmn+MmhhWzz2jFvPXsRvTka9Q2ZHRuKriV6B" +
        "SMSfE/AVXJpx4/NBJJbRw2Y0kNUzkJ8THR0xpzfnZ0WfWMPAzOHmzWKPbsTXt2803DpOva0lVTA3YGZfa+BER8de9A7lm9k5mB20" +
        "QMmOkJfJd20vjdXukY7+seYT/X9XhYcj2CwBAA==";

        private static byte[] _blob;
        public static byte[] Blob
        {
            get
            {
                if (_blob != null) return _blob;
                byte[] gz = Convert.FromBase64String(B64);
                using (var ms = new MemoryStream(gz))
                using (var gs = new GZipStream(ms, CompressionMode.Decompress))
                using (var outMs = new MemoryStream())
                { gs.CopyTo(outMs); _blob = outMs.ToArray(); }
                return _blob;
            }
        }

        private static TTNode315 _root;
        public static TTNode315 Root
        {
            get
            {
                if (_root != null) return _root;
                int p = 0;
                _root = UnityFSTextureConverter.ParseTypeTree(Blob, ref p, Blob.Length);
                return _root;
            }
        }
    }

    // 新对象写入时的精确覆盖：路径 -> 叶子/字符串原始字节，路径(Array节点) -> 元素数
    internal sealed class UpgradeCtx330
    {
        public Dictionary<string, byte[]> Leaf = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        public Dictionary<string, int> Count = new Dictionary<string, int>(StringComparer.Ordinal);
        public Dictionary<string, byte[]> Raw = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        public Dictionary<string, int> OldCount = new Dictionary<string, int>(StringComparer.Ordinal);
    }

    internal static class ShaderTreeUpgrade330
    {
        private static readonly string[] BuiltinKeywords = {
            "STEREO_INSTANCING_ON","UNITY_SINGLE_PASS_STEREO","STEREO_MULTIVIEW_ON",
            "STEREO_CUBEMAP_RENDER_ON","FOG_LINEAR","FOG_EXP","FOG_EXP2","INSTANCING_ON",
            "SHADOWS_DEPTH","SHADOWS_CUBE","POINT","SPOT"
        };

        public static byte[] Remap(byte[] src, int baseOff, int alignBase, int expectSize,
                                   TTNode315 oldRoot, List<int> cbBlobIndices)
        {
            var c = new UpgradeCtx330();
            int calc = ReadOld(oldRoot, src, baseOff, alignBase, 0, "", c);
            if (calc != expectSize) return null;
            if (!BuildOverrides(c, cbBlobIndices)) return null;
            var b = new List<byte>(expectSize + 4096);
            WriteNode(ShaderTypeTree2022.Root, "", c, b);
            return b.ToArray();
        }

        internal static int ReadOld(TTNode315 n, byte[] d, int baseOff, int alignBase, int pos,
                                   string path, UpgradeCtx330 c)
        {
            string t = n.Type;
            if (t == "string" || t == "TypelessData")
            {
                int ln = UnityFSTextureConverter.ReadI32LE(d, baseOff + pos);
                int tot = 4 + Math.Max(ln, 0);
                if (baseOff + pos + tot > d.Length) return pos;
                c.Raw[path] = Slice(d, baseOff + pos, tot);
                pos += tot;
                if (t == "string") pos = UnityFSTextureConverter.AlignAbs(alignBase, pos);
            }
            else if (t == "Array" && n.Children.Count >= 2)
            {
                int cnt = UnityFSTextureConverter.ReadI32LE(d, baseOff + pos);
                c.OldCount[path] = cnt;
                pos += 4;
                if (cnt < 0 || cnt > 100000) return pos;
                TTNode315 elem = n.Children[1];
                int es = UnityFSTextureConverter.FixedSize(elem);
                if (es > 0)
                {
                    for (int i = 0; i < cnt; i++)
                    {
                        string ep = path + "[" + i + "]";
                        c.Raw[ep] = Slice(d, baseOff + pos, es);
                        pos += es;
                    }
                }
                else
                {
                    for (int i = 0; i < cnt; i++)
                        pos = ReadOld(elem, d, baseOff, alignBase, pos, path + "[" + i + "]", c);
                }
            }
            else if (n.Children.Count > 0)
            {
                foreach (TTNode315 ch in n.Children)
                    pos = ReadOld(ch, d, baseOff, alignBase, pos, path + "/" + ch.Name, c);
            }
            else
            {
                int sz = UnityFSTextureConverter.FixedSize(n);
                c.Raw[path] = Slice(d, baseOff + pos, sz);
                pos += sz;
            }
            if ((n.Meta & 0x4000) != 0)
                pos = UnityFSTextureConverter.AlignAbs(alignBase, pos);
            return pos;
        }

        internal static void WriteNode(TTNode315 n, string path, UpgradeCtx330 c, List<byte> b)
        {
            string t = n.Type;
            if (t == "string" || t == "TypelessData")
            {
                byte[] v;
                if (GetVal(c, path, out v)) AddBytes(b, v);
                else AddI32(b, 0);
                if (t == "string") while ((b.Count & 3) != 0) b.Add(0);
            }
            else if (t == "Array" && n.Children.Count >= 2)
            {
                int cnt;
                if (!c.Count.TryGetValue(path, out cnt) && !c.OldCount.TryGetValue(path, out cnt)) cnt = 0;
                AddI32(b, cnt);
                TTNode315 elem = n.Children[1];
                int es = UnityFSTextureConverter.FixedSize(elem);
                if (es > 0)
                {
                    for (int i = 0; i < cnt; i++)
                    {
                        byte[] v;
                        if (GetVal(c, path + "[" + i + "]", out v))
                            AddSized(b, v, es);
                        else AddZeros(b, es);
                    }
                }
                else
                {
                    for (int i = 0; i < cnt; i++)
                        WriteNode(elem, path + "[" + i + "]", c, b);
                }
            }
            else if (n.Children.Count > 0)
            {
                foreach (TTNode315 ch in n.Children)
                    WriteNode(ch, path + "/" + ch.Name, c, b);
            }
            else
            {
                int sz = UnityFSTextureConverter.FixedSize(n);
                byte[] v;
                if (GetVal(c, path, out v)) AddSized(b, v, sz);
                else AddZeros(b, sz);
            }
            if ((n.Meta & 0x4000) != 0)
                while ((b.Count & 3) != 0) b.Add(0);
        }

        // 构造 2022.3 新增字段的精确值；旧字段按同名路径自动搬运
        internal static bool BuildOverrides(UpgradeCtx330 c, List<int> cbBlobIndices)
        {
            // 1) stageCounts：每个 pass 的 program stage 数（m_ProgramMask 的置位数，对齐真实 iOS）
            var masks = new List<int>();
            foreach (var kv in c.Raw)
            {
                if (kv.Key.EndsWith("/m_ProgramMask", StringComparison.Ordinal) && kv.Value.Length == 4)
                    masks.Add(UnityFSTextureConverter.ReadI32LE(kv.Value, 0));
            }
            // 按路径字典序即 pass 顺序
            var sk = new List<string>();
            foreach (var kv in c.Raw)
                if (kv.Key.EndsWith("/m_ProgramMask", StringComparison.Ordinal)) sk.Add(kv.Key);
            sk.Sort(StringComparer.Ordinal);
            c.Count["/stageCounts/Array"] = sk.Count;
            for (int i = 0; i < sk.Count; i++)
            {
                byte[] v;
                int mask = c.Raw.TryGetValue(sk[i], out v) && v.Length == 4
                    ? UnityFSTextureConverter.ReadI32LE(v, 0) : 2;
                int bits = 0; uint mm = (uint)mask;
                while (mm != 0) { bits += (int)(mm & 1); mm >>= 1; }
                if (bits == 0) bits = 2;
                c.Leaf["/stageCounts/Array[" + i + "]"] = I32(bits);
            }

            // 2) m_KeywordNames / m_KeywordFlags / m_CustomEditorForRenderPipelines
            string kwBase = "/m_ParsedForm/m_KeywordNames/Array";
            c.Count[kwBase] = BuiltinKeywords.Length;
            for (int i = 0; i < BuiltinKeywords.Length; i++)
                c.Leaf[kwBase + "[" + i + "]"] = Str(BuiltinKeywords[i]);
            c.Count["/m_ParsedForm/m_KeywordFlags/Array"] = BuiltinKeywords.Length;
            c.Count["/m_ParsedForm/m_CustomEditorForRenderPipelines/Array"] = 0;

            // 3) 每个 SerializedProgram 的 m_PlayerSubPrograms / m_ParameterBlobIndices
            var progs = new List<string>();
            foreach (var kv in c.OldCount)
                if (kv.Key.EndsWith("/m_SubPrograms/Array", StringComparison.Ordinal))
                    progs.Add(kv.Key.Substring(0, kv.Key.Length - "/m_SubPrograms/Array".Length));
            progs.Sort(StringComparer.Ordinal);

            foreach (string P in progs)
            {
                int n;
                if (!c.OldCount.TryGetValue(P + "/m_SubPrograms/Array", out n) || n <= 0)
                {
                    // 无旧变体的 program：新字段留空数组
                    c.Count[P + "/m_PlayerSubPrograms/Array"] = 0;
                    c.Count[P + "/m_ParameterBlobIndices/Array"] = 0;
                    c.Count[P + "/m_SerializedKeywordStateMask/Array"] = 0;
                    continue;
                }

                // 逐旧 subprogram 提取 blobIndex / gpuProgramType / keyword indices
                var subs = new List<SubProg330>();
                for (int k = 0; k < n; k++)
                {
                    string s = P + "/m_SubPrograms/Array[" + k + "]";
                    var sp = new SubProg330();
                    byte[] v;
                    if (c.Raw.TryGetValue(s + "/m_BlobIndex", out v) && v.Length >= 4)
                        sp.BlobIndex = UnityFSTextureConverter.ReadI32LE(v, 0);
                    if (c.Raw.TryGetValue(s + "/m_GpuProgramType", out v) && v.Length >= 1)
                        sp.GpuType = (sbyte)v[0];
                    int kc;
                    if (c.OldCount.TryGetValue(s + "/m_GlobalKeywordIndices/Array", out kc))
                        for (int t = 0; t < kc; t++)
                        {
                            byte[] u;
                            if (c.Raw.TryGetValue(s + "/m_GlobalKeywordIndices/Array[" + t + "]", out u) && u.Length >= 2)
                                sp.Keywords.Add(UnityFSTextureConverter.ReadU16LE(u, 0));
                        }
                    if (c.OldCount.TryGetValue(s + "/m_LocalKeywordIndices/Array", out kc))
                        for (int t = 0; t < kc; t++)
                        {
                            byte[] u;
                            if (c.Raw.TryGetValue(s + "/m_LocalKeywordIndices/Array[" + t + "]", out u) && u.Length >= 2)
                            {
                                int w = UnityFSTextureConverter.ReadU16LE(u, 0);
                                if (!sp.Keywords.Contains(w)) sp.Keywords.Add(w);
                            }
                        }
                    sp.ParamBlob = PickParamBlob(cbBlobIndices, sp.BlobIndex, sp.GpuType);
                    subs.Add(sp);
                }

                // 4 个分组槽全部注册同一批精确 GpuProgram，保证任何 tier/platform 查询都能命中
                const int Groups = 4;
                string psBase = P + "/m_PlayerSubPrograms/Array";
                string piBase = P + "/m_ParameterBlobIndices/Array";
                c.Count[psBase] = Groups;
                c.Count[piBase] = Groups;
                for (int g = 0; g < Groups; g++)
                {
                    string pg = psBase + "[" + g + "]";
                    string ig = piBase + "[" + g + "]";
                    c.Count[pg + "/Array"] = subs.Count;
                    c.Count[ig + "/Array"] = subs.Count;
                    for (int k = 0; k < subs.Count; k++)
                    {
                        SubProg330 sp = subs[k];
                        string se = pg + "/Array[" + k + "]";
                        c.Leaf[se + "/m_BlobIndex"] = I32(sp.BlobIndex);
                        c.Leaf[se + "/m_ShaderRequirements"] = I64(1);
                        c.Leaf[se + "/m_GpuProgramType"] = new byte[] { (byte)sp.GpuType };
                        c.Count[se + "/m_KeywordIndices/Array"] = sp.Keywords.Count;
                        for (int t = 0; t < sp.Keywords.Count; t++)
                            c.Leaf[se + "/m_KeywordIndices/Array[" + t + "]"] = U16(sp.Keywords[t]);
                        c.Leaf[ig + "/Array[" + k + "]"] = I32(sp.ParamBlob);
                    }
                }
                // SerializedProgram.m_SerializedKeywordStateMask：内置 keyword 全集
                c.Count[P + "/m_SerializedKeywordStateMask/Array"] = BuiltinKeywords.Length;
                for (int t = 0; t < BuiltinKeywords.Length; t++)
                    c.Leaf[P + "/m_SerializedKeywordStateMask/Array[" + t + "]"] = U16(t);
            }

            // 4) 旧 int -> 新 SInt64 的字段长度转换（editor-only 数据，仍需与 TypeTree 对齐）
            var fix = new List<string>();
            foreach (var kv in c.Raw)
                if (kv.Key.EndsWith("/m_ShaderRequirements", StringComparison.Ordinal) && kv.Value.Length == 4)
                    fix.Add(kv.Key);
            foreach (string k in fix) c.Leaf[k] = I64(UnityFSTextureConverter.ReadI32LE(c.Raw[k], 0));
            return true;
        }

        private sealed class SubProg330
        {
            public int BlobIndex;
            public sbyte GpuType;
            public int ParamBlob;
            public List<int> Keywords = new List<int>();
        }

        // 参数表索引：优先取该 GpuProgram 之前最近的 type=2 cbuffer 表；否则取第一张
        private static int PickParamBlob(List<int> cb, int blobIndex, sbyte gpuType)
        {
            if (cb == null || cb.Count == 0) return 0;
            int best = cb[0];
            foreach (int x in cb) if (x <= blobIndex) best = x;
            return best;
        }

        private static bool GetVal(UpgradeCtx330 c, string path, out byte[] v)
        {
            if (c.Leaf.TryGetValue(path, out v)) return true;
            return c.Raw.TryGetValue(path, out v);
        }

        internal static byte[] Slice(byte[] d, int p, int n)
        {
            if (n < 0) n = 0;
            if (p < 0 || p > d.Length) return new byte[0];
            if (p + n > d.Length) n = d.Length - p;
            byte[] r = new byte[n];
            Buffer.BlockCopy(d, p, r, 0, n);
            return r;
        }
        private static void AddBytes(List<byte> b, byte[] v) { b.AddRange(v); }
        internal static void AddSized(List<byte> b, byte[] v, int sz)
        {
            for (int i = 0; i < sz; i++) b.Add(i < v.Length ? v[i] : (byte)0);
        }
        internal static void AddZeros(List<byte> b, int n) { for (int i = 0; i < n; i++) b.Add(0); }
        internal static void AddI32(List<byte> b, int v)
        {
            uint x = (uint)v;
            b.Add((byte)x); b.Add((byte)(x >> 8)); b.Add((byte)(x >> 16)); b.Add((byte)(x >> 24));
        }
        private static byte[] I32(int v) { var b = new List<byte>(4); AddI32(b, v); return b.ToArray(); }
        private static byte[] I64(long v)
        {
            byte[] r = new byte[8]; ulong x = (ulong)v;
            for (int i = 0; i < 8; i++) r[i] = (byte)(x >> (8 * i));
            return r;
        }
        private static byte[] U16(int v) { return new byte[] { (byte)v, (byte)(v >> 8) }; }
        internal static byte[] Str(string s)
        {
            byte[] t = Encoding.UTF8.GetBytes(s);
            byte[] r = new byte[4 + t.Length];
            AddI32(new List<byte>(), 0); // 保持编码路径一致
            r[0] = (byte)t.Length; r[1] = (byte)(t.Length >> 8);
            r[2] = (byte)(t.Length >> 16); r[3] = (byte)(t.Length >> 24);
            Buffer.BlockCopy(t, 0, r, 4, t.Length);
            return r;
        }
    }
}
