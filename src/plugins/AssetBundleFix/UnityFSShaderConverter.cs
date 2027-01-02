// [R330] 加载期 Windows(D3D11) Shader → iOS(Metal) 精确变体转换（纯托管、零 Unity 依赖）
//
// R315/R318/R321 真机：平台标记与 BC3 纹理已修，但 24 个模组自定义 shader
// 只有 D3D11 DXBC blob（platform=4），iOS 报 "Desired shader compiler platform 14
// is not available in shader blob"，效果退化。
// 本转换器按 shader 名 + subprogram 索引查内嵌的 HLSLcc 精确 MSL 表，将
// Windows ShaderSubProgram (201806140 / D3D11) 重建为 iOS ShaderSubProgram
// (202012090 / Metal, 0xF00DCAFE 容器 + 明文 MSL)，逐项还原 channels/type，
// 保持与 PC 完全一致的绘制语义，且跨模组通用（按名匹配）。
// 零改 UnityFramework、零跳过、零回退映射冒充精确移植。
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace IceInEx
{
    internal sealed class ObjInfo322
    {
        public int EntryOff;   // 对象表 24 字节项起点（bundle 绝对偏移）
        public int RelStart;   // byteStart（相对 dataOffset）
        public int Size;
        public int TypeId;
        public int AbsStart(int fileStart, int dataOffset) { return fileStart + dataOffset + RelStart; }
    }

    internal sealed class ShaderObj322
    {
        public int FileStart;      // SerializedFile 在 bundle 中的绝对起点
        public int OldFileSize;
        public int ObjStart;       // Shader 对象在 bundle 中的绝对起点
        public int OldSize;
        public string Name;
        public int BlobCountOff;   // compressedBlob/Array 的 count 字段偏移（对象内相对）
        public int PlatformOff;    // platforms/Array 的 count 字段偏移
        public int OffsetsOff;     // offsets/Array/[]/Array 的 count 字段偏移
        public int CLenOff;        // compressedLengths/Array/[]/Array 的 count 字段偏移
        public int DLenOff;        // decompressedLengths/Array/[]/Array 的 count 字段偏移
        public List<int> GpuTypeOffs = new List<int>();
        public List<int> PassPlatformOffs = new List<int>();
        public List<int> BlobIndexOffs = new List<int>();
        public byte[] NewData;
    }

    public static class UnityFSShaderConverter
    {
        public static Action<string> Log = delegate { };

        internal const int VERSION_IOS = 202012090;
        internal const int PLATFORM_IOS = 14;
        internal const int METAL_VS = 23;
        internal const int METAL_FS = 24;
        internal static readonly uint CODE_MAGIC = 0xF00DCAFE;

        // 真实 iOS 样本（Among Us iOS resources.assets）的 0xF00DCAFE 容器头 60 字节
        internal static readonly byte[] CodeHead = new byte[] {
            0xfe,0xca,0x0d,0xf0, 0x30,0x00,0x00,0x00, 0x06,0x00,0x00,0x00, 0x3c,0x00,0x00,0x00,
            0x00,0x00,0x00,0x00, 0x00,0x00,0x00,0x00, 0x00,0x00,0x00,0x00, 0x00,0x00,0x00,0x00,
            0x00,0x00,0x00,0x00, 0x25,0x00,0x00,0x00, 0xff,0xff,0xff,0xff, 0x00,0x00,0x00,0x00,
            (byte)'x',(byte)'l',(byte)'a',(byte)'t',(byte)'M',(byte)'t',(byte)'l',(byte)'M',
            (byte)'a',(byte)'i',(byte)'n',0x00
        };

        // D3D11 vertex semantic -> Metal 紧凑 attribute 排名（与 HLSLcc [[attribute(n)]] 一致）
        private static readonly int[] SemOrder = { 0, 1, 2, 3, 5, 6, 7, 8, 9, 10, 11, 12 };

        public static byte[] Convert(byte[] bundle)
        {
            if (bundle == null || bundle.Length < 80) return null;
            if (!(bundle[0] == 'U' && bundle[1] == 'n' && bundle[2] == 'i' && bundle[3] == 't' &&
                  bundle[4] == 'y' && bundle[5] == 'F' && bundle[6] == 'S' && bundle[7] == 0)) return null;
            int p = 12;
            p = UnityFSTextureConverter.SkipCstr(bundle, p); // "5.x.x"
            int verStrStart = p;
            int verStrEnd = UnityFSTextureConverter.SkipCstr(bundle, p); // Unity 版本串
            p = verStrEnd;
            // 上面已跳过两个 cstr；p 现指向 declaredSize（offset 30）
            if (p + 20 > bundle.Length) return null;
            long declaredSize = UnityFSTextureConverter.ReadI64BE(bundle, p); p += 8;
            int cbs = UnityFSTextureConverter.ReadI32BE(bundle, p); p += 4;
            int ubs = UnityFSTextureConverter.ReadI32BE(bundle, p); p += 4;
            int flags = UnityFSTextureConverter.ReadI32BE(bundle, p); p += 4;
            if (cbs <= 0 || ubs <= 0 || cbs > bundle.Length) return null;
            long bundleSize = (declaredSize > 0 && declaredSize <= bundle.Length) ? declaredSize : bundle.Length;
            int biStart = (p + 15) & ~15;
            if (biStart >= bundleSize || biStart + cbs > bundleSize) return null;
            int biOff = (flags & 0x80) != 0 ? (int)(bundleSize - cbs) : biStart;
            byte[] bi = UnityFSConverter.DecompressBlock(bundle, biOff, cbs, ubs, flags & 0x3F);
            if (bi == null || bi.Length < 30) return null;
            int q = 16;
            int nBlocks = UnityFSTextureConverter.ReadI32BE(bi, q); q += 4;
            if (nBlocks < 1 || nBlocks > 32) return null;
            for (int i = 0; i < nBlocks; i++)
            {
                if (q + 10 > bi.Length) return null;
                q += 10;
            }
            if (q + 4 > bi.Length) return null;
            int nDirs = UnityFSTextureConverter.ReadI32BE(bi, q); q += 4;
            if (nDirs < 0 || nDirs > 64) return null;
            FsDir[] dirs = new FsDir[nDirs];
            for (int i = 0; i < nDirs; i++)
            {
                if (q + 20 > bi.Length) return null;
                dirs[i].offset = UnityFSTextureConverter.ReadI64BE(bi, q); q += 8;
                dirs[i].size = UnityFSTextureConverter.ReadI64BE(bi, q); q += 8;
                dirs[i].flags = (uint)UnityFSTextureConverter.ReadI32BE(bi, q); q += 4;
                int e = UnityFSTextureConverter.IndexOfZero(bi, q, bi.Length);
                if (e < 0) return null;
                dirs[i].name = Encoding.UTF8.GetString(bi, q, e - q);
                q = e + 1;
            }
            int hdrLen = p;
            int biDest = (hdrLen + 15) & ~15;
            int dataStart = biDest + ubs;
            byte[] biOld = new byte[ubs];
            Buffer.BlockCopy(bi, 0, biOld, 0, ubs);
            if (dataStart <= 0 || dataStart >= bundle.Length) return null;
            MetaCache330.Clear();
            var fixes = new List<ShaderObj322>();
            int shaderCount = 0;
            foreach (FsDir dir in dirs)
            {
                if (dir.name.EndsWith(".resS", StringComparison.OrdinalIgnoreCase) ||
                    dir.name.EndsWith(".resource", StringComparison.OrdinalIgnoreCase)) continue;
                if (dir.offset < 0 || dir.size < 64 || dir.offset + dir.size > bundle.Length - dataStart) continue;
                int fileStart = dataStart + (int)dir.offset;
                if (!ParseSerializedFile(bundle, fileStart, (int)dir.size, fixes, ref shaderCount)) return null;
            }
            if (fixes.Count == 0) return null;

            var byFileForSize = new Dictionary<int, List<ShaderObj322>>();
            foreach (ShaderObj322 f in fixes)
            {
                List<ShaderObj322> lst;
                if (!byFileForSize.TryGetValue(f.FileStart, out lst))
                { lst = new List<ShaderObj322>(); byFileForSize[f.FileStart] = lst; }
                lst.Add(f);
            }
            // 计算每个 dir 的新大小：按 8 字节对象对齐逐项重算 SerializedFile 数据区
            var deltas = new long[dirs.Length];
            for (int i = 0; i < dirs.Length; i++)
            {
                int srcStart = dataStart + (int)dirs[i].offset;
                List<ShaderObj322> fl;
                if (byFileForSize.TryGetValue(srcStart, out fl))
                {
                    long newSize = ComputeNewFileSize(bundle, srcStart, (int)dirs[i].size, fl);
                    if (newSize <= 0) return null;
                    deltas[i] = newSize - dirs[i].size;
                }
            }
            long newTotal = 0;
            FsDir[] newDirs = new FsDir[dirs.Length];
            for (int i = 0; i < dirs.Length; i++)
            {
                newDirs[i] = dirs[i];
                newDirs[i].offset = newTotal;
                newDirs[i].size = dirs[i].size + deltas[i];
                newTotal += newDirs[i].size;
            }
            byte[] biNew = UnityFSTextureConverter.BuildBlocksInfo(biOld, newTotal, newDirs);
            if (biNew == null) return null;
            int newDataStart = biDest + biNew.Length;
            long newSizeLong = (long)newDataStart + newTotal;
            if (newSizeLong > int.MaxValue) return null;

            byte[] outBuf = new byte[(int)newSizeLong];
            Buffer.BlockCopy(bundle, 0, outBuf, 0, hdrLen);
            // [R331] UnityFS header 内 Unity 版本串与 SerializedFile 版本串同步升到 2022.3.44f1（等长原地替换）
            byte[] hdrVer = Encoding.UTF8.GetBytes("2022.3.44f1");
            if (verStrEnd - verStrStart == hdrVer.Length + 1)
                Buffer.BlockCopy(hdrVer, 0, outBuf, verStrStart, hdrVer.Length);
            UnityFSTextureConverter.WriteI64BE(outBuf, hdrLen - 20, newSizeLong);
            UnityFSTextureConverter.WriteI32BE(outBuf, hdrLen - 12, biNew.Length);
            UnityFSTextureConverter.WriteI32BE(outBuf, hdrLen - 8, biNew.Length);
            int newFlags = UnityFSTextureConverter.ReadI32BE(bundle, hdrLen - 4) & ~0x3F & ~0x80;
            UnityFSTextureConverter.WriteI32BE(outBuf, hdrLen - 4, newFlags);
            Buffer.BlockCopy(biNew, 0, outBuf, biDest, biNew.Length);

            // 逐 dir 拷贝数据；对含 shader 的 SerializedFile 按对象重建
            for (int i = 0; i < dirs.Length; i++)
            {
                int srcStart = dataStart + (int)dirs[i].offset;
                int dstStart = newDataStart + (int)newDirs[i].offset;
                List<ShaderObj322> fl;
                if (byFileForSize.TryGetValue(srcStart, out fl))
                {
                    if (!RebuildSerializedFile(bundle, srcStart, (int)dirs[i].size, outBuf, dstStart, fl))
                        return null;
                }
                else
                {
                    Buffer.BlockCopy(bundle, srcStart, outBuf, dstStart, (int)dirs[i].size);
                }
            }
            Log("[R331] Windows→iOS Metal shader 转换 + 整份 SerializedFile 升代 2022.3.44f1 完成：shader=" +
                shaderCount + "，对象=" + fixes.Count + "，bundle " + bundle.Length + "→" + outBuf.Length + " bytes");
            return outBuf;
        }

        // Unity 2020.3 SerializedFile 对象数据按 8 字节对齐，且对象表项按文件相对偏移 4 字节对齐
        private static long Align8(long v) { return (v + 7) & ~7L; }

        private static bool ParseSerializedHeader(byte[] d, int start, int size,
                                                  out int dataOffset, out int[] classIds,
                                                  out TTNode315[] roots, out List<ObjInfo322> objs)
        {
            dataOffset = 0; classIds = null; roots = null; objs = null;
            if (size < 64 || start + size > d.Length) return false;
            if (UnityFSTextureConverter.ReadI32BE(d, start + 8) != 22) return false;
            if (d[start + 16] != 0) return false;
            int metaSize = UnityFSTextureConverter.ReadI32BE(d, start + 20);
            long declared = UnityFSTextureConverter.ReadI64BE(d, start + 24);
            long doff = UnityFSTextureConverter.ReadI64BE(d, start + 32);
            if (declared != size || doff <= 0 || doff >= size) return false;
            if (metaSize <= 0 || start + 48 + metaSize > start + size) return false;

            int p = start + 48;
            int verEnd = UnityFSTextureConverter.IndexOfZero(d, p, Math.Min(start + size, p + 128));
            if (verEnd < 0) return false;
            p = verEnd + 1;
            if (p + 6 > start + size) return false;
            p += 4;
            bool enableTT = d[p++] != 0;
            int typeCount = UnityFSTextureConverter.ReadI32LE(d, p); p += 4;
            if (typeCount < 0 || typeCount > 512) return false;
            classIds = new int[typeCount];
            roots = new TTNode315[typeCount];
            for (int ti = 0; ti < typeCount; ti++)
            {
                if (p + 23 > start + size) return false;
                classIds[ti] = UnityFSTextureConverter.ReadI32LE(d, p);
                p += 23;
                if (enableTT)
                {
                    if (p + 8 > start + size) return false;
                    roots[ti] = UnityFSTextureConverter.ParseTypeTree(d, ref p, start + size);
                    if (roots[ti] == null) return false;
                    if (p + 4 > start + size) return false;
                    int depCount = UnityFSTextureConverter.ReadI32LE(d, p); p += 4;
                    if (depCount < 0 || depCount > 4096 || p + depCount * 4 > start + size) return false;
                    p += depCount * 4;
                }
            }
            if (p + 4 > start + size) return false;
            int objCount = UnityFSTextureConverter.ReadI32LE(d, p); p += 4;
            if (objCount < 0 || objCount > 200000) return false;
            objs = new List<ObjInfo322>(objCount);
            for (int oi = 0; oi < objCount; oi++)
            {
                p = start + UnityFSTextureConverter.Align4(p - start);
                if (p + 24 > start + size) return false;
                long rel = UnityFSTextureConverter.ReadI64LE(d, p + 8);
                int bsz = UnityFSTextureConverter.ReadI32LE(d, p + 16);
                int tid = UnityFSTextureConverter.ReadI32LE(d, p + 20);
                if (rel < 0 || rel > int.MaxValue || bsz < 0 || rel + bsz > size - doff || tid < 0 || tid >= typeCount)
                    return false;
                objs.Add(new ObjInfo322 { EntryOff = p, RelStart = (int)rel, Size = bsz, TypeId = tid });
                p += 24;
            }
            dataOffset = (int)doff;
            return true;
        }

        // [R331] 重建 SerializedFile 元数据：全部 class 的 TypeTree 换成官方 2022.3.44f1 树，
        // 版本串同步升 2022.3.44f1，与重写后的对象数据、UnityFS header 完全一致；
        // 对象表项与尾部 scriptTypes/externalRefs 按原语义搬运。
        private sealed class MetaInfo330
        {
            public byte[] Meta;       // 文件 +48 起的 metadata 内容（不含尾部 8 字节对齐补零）
            public int NewDoff;
            public int[] EntryOffs;   // 对象表项在 Meta 内的偏移（相对 +48）
        }
        private static readonly Dictionary<int, MetaInfo330> MetaCache330 = new Dictionary<int, MetaInfo330>();

        private static MetaInfo330 BuildNewMeta(byte[] src, int srcStart, int doff)
        {
            MetaInfo330 cached;
            if (MetaCache330.TryGetValue(srcStart, out cached)) return cached;
            int p = srcStart + 48;
            int limit = srcStart + doff;
            int verEnd = UnityFSTextureConverter.IndexOfZero(src, p, Math.Min(limit, p + 128));
            if (verEnd < 0) return null;
            p = verEnd + 1;
            if (p + 9 > limit) return null;
            int platOff = p; p += 4;
            bool enableTT = src[p++] != 0;
            int tc = UnityFSTextureConverter.ReadI32LE(src, p); p += 4;
            if (tc < 0 || tc > 512 || !enableTT) return null;

            var o = new List<byte>(doff - 48 + 8192);
            // [R331] 全部 TypeTree、全部对象、版本串、UnityFS header 一致升到 2022.3.44f1
            byte[] vb = Encoding.UTF8.GetBytes("2022.3.44f1");
            o.AddRange(vb); o.Add(0);
            for (int i = 0; i < 4; i++) o.Add(src[platOff + i]);
            o.Add(1);
            AddI32LE(o, tc);
            for (int ti = 0; ti < tc; ti++)
            {
                if (p + 23 > limit) return null;
                int cid = UnityFSTextureConverter.ReadI32LE(src, p);
                for (int i = 0; i < 23; i++) o.Add(src[p + i]);
                p += 23;
                if (p + 8 > limit) return null;
                int nc = UnityFSTextureConverter.ReadI32LE(src, p);
                int ss = UnityFSTextureConverter.ReadI32LE(src, p + 4);
                if (nc < 1 || nc > 8192 || ss < 0 || ss > 4 * 1024 * 1024) return null;
                int blen = 8 + nc * 32 + ss;
                if (p + blen > limit) return null;
                byte[] ttBlob = TypeTree2022Blobs.Get(cid);
                if (ttBlob == null) return null;
                o.AddRange(ttBlob);
                p += blen;
                if (p + 4 > limit) return null;
                int dc = UnityFSTextureConverter.ReadI32LE(src, p); p += 4;
                AddI32LE(o, dc);
                if (dc < 0 || dc > 4096 || p + dc * 4 > limit) return null;
                for (int i = 0; i < dc * 4; i++) o.Add(src[p + i]);
                p += dc * 4;
            }
            if (p + 4 > limit) return null;
            int oc = UnityFSTextureConverter.ReadI32LE(src, p); p += 4;
            if (oc < 0 || oc > 200000) return null;
            // objCount 紧接着 type 数据，Unity 不做对齐；目标侧保持同一相对位置
            AddI32LE(o, oc);
            var ents = new int[oc];
            for (int oi = 0; oi < oc; oi++)
            {
                // 源：对象表项按文件相对偏移 4 字节对齐；目标：按 48+o.Count 4 字节对齐
                p = srcStart + ((p - srcStart + 3) & ~3);
                while (((48 + o.Count) & 3) != 0) o.Add(0);
                if (p + 24 > limit) return null;
                ents[oi] = o.Count;
                for (int i = 0; i < 24; i++) o.Add(src[p + i]);
                p += 24;
            }
            // [R330b] 对象表之后还有 scriptTypes / externalRefs（含 Resources/unity_builtin_extra），
            // 必须原样保留到 doff，否则 Unity 2022.3 拒载整个 AssetBundle。
            while (p < srcStart + doff) { o.Add(src[p]); p++; }
            var mi = new MetaInfo330 {
                Meta = o.ToArray(),
                NewDoff = (int)Align8(48 + o.Count),
                EntryOffs = ents
            };
            MetaCache330[srcStart] = mi;
            return mi;
        }

        private static void AddI32LE(List<byte> b, int v)
        {
            uint x = (uint)v;
            b.Add((byte)x); b.Add((byte)(x >> 8)); b.Add((byte)(x >> 16)); b.Add((byte)(x >> 24));
        }

        private static long ComputeObjectDataSize(List<ObjInfo322> objs, Dictionary<int, ShaderObj322> fixByAbs,
                                                  int fileStart, int dataOffset)
        {
            long cur = 0;
            for (int i = 0; i < objs.Count; i++)
            {
                ObjInfo322 o = objs[i];
                ShaderObj322 f;
                int sz = fixByAbs.TryGetValue(o.AbsStart(fileStart, dataOffset), out f) ? f.NewData.Length : o.Size;
                cur += sz;
                if (i + 1 < objs.Count) cur = Align8(cur);
            }
            return cur;
        }

        private static long ComputeNewFileSize(byte[] src, int srcStart, int srcSize, List<ShaderObj322> fixes)
        {
            int doff; int[] cids; TTNode315[] roots; List<ObjInfo322> objs;
            if (!ParseSerializedHeader(src, srcStart, srcSize, out doff, out cids, out roots, out objs)) return -1;
            var fixByAbs = new Dictionary<int, ShaderObj322>();
            foreach (ShaderObj322 f in fixes) fixByAbs[f.ObjStart] = f;
            MetaInfo330 mi = BuildNewMeta(src, srcStart, doff);
            if (mi == null) return -1;
            return mi.NewDoff + ComputeObjectDataSize(objs, fixByAbs, srcStart, doff);
        }

        private static bool RebuildSerializedFile(byte[] src, int srcStart, int srcSize,
                                                  byte[] dst, int dstStart, List<ShaderObj322> fixes)
        {
            int doff; int[] cids; TTNode315[] roots; List<ObjInfo322> objs;
            if (!ParseSerializedHeader(src, srcStart, srcSize, out doff, out cids, out roots, out objs)) return false;
            var fixByAbs = new Dictionary<int, ShaderObj322>();
            foreach (ShaderObj322 f in fixes) fixByAbs[f.ObjStart] = f;
            long newDataSize = ComputeObjectDataSize(objs, fixByAbs, srcStart, doff);
            MetaInfo330 mi = BuildNewMeta(src, srcStart, doff);
            if (mi == null || mi.EntryOffs.Length != objs.Count) return false;

            // [R330c] 头部 48 字节 + 重建后的 metadata（class 48 TypeTree 已换成 2022.3 官方树，
            // 版本串由 mi.Meta 原样带出，不单独硬编码升代）
            Buffer.BlockCopy(src, srcStart, dst, dstStart, 48);
            UnityFSTextureConverter.WriteI32BE(dst, dstStart + 20, mi.Meta.Length);
            UnityFSTextureConverter.WriteI64BE(dst, dstStart + 24, mi.NewDoff + newDataSize);
            UnityFSTextureConverter.WriteI64BE(dst, dstStart + 32, mi.NewDoff);
            Buffer.BlockCopy(mi.Meta, 0, dst, dstStart + 48, mi.Meta.Length);
            // metadata 尾部补零到 8 字节对齐的 doff
            for (int z = 48 + mi.Meta.Length; z < mi.NewDoff; z++) dst[dstStart + z] = 0;

            long cur = 0;
            for (int i = 0; i < objs.Count; i++)
            {
                ObjInfo322 o = objs[i];
                int absStart = o.AbsStart(srcStart, doff);
                ShaderObj322 f;
                // [R330] 目标对象表项位置按新 metadata 内的偏移定位
                int entryDst = dstStart + 48 + mi.EntryOffs[i];
                if (fixByAbs.TryGetValue(absStart, out f))
                {
                    UnityFSTextureConverter.WriteI64LE(dst, entryDst + 8, cur);
                    UnityFSTextureConverter.WriteI32LE(dst, entryDst + 16, f.NewData.Length);
                    Buffer.BlockCopy(f.NewData, 0, dst, dstStart + mi.NewDoff + (int)cur, f.NewData.Length);
                    cur += f.NewData.Length;
                }
                else
                {
                    UnityFSTextureConverter.WriteI64LE(dst, entryDst + 8, cur);
                    Buffer.BlockCopy(src, absStart, dst, dstStart + mi.NewDoff + (int)cur, o.Size);
                    cur += o.Size;
                }
                if (i + 1 < objs.Count) cur = Align8(cur);
            }
            return cur == newDataSize;
        }

        // [R331] 逐对象精确升代：Shader 走 Metal blob 转换 + 2022.3 对象树重排，
        // 其余 9 个 class 走官方 2020.3→2022.3 TypeTree 逐字段搬运；任一失败则整包拒绝。
        private static bool ParseSerializedFile(byte[] d, int start, int size, List<ShaderObj322> fixes,
                                                ref int shaderCount)
        {
            int doff; int[] classIds; TTNode315[] roots; List<ObjInfo322> objs;
            if (!ParseSerializedHeader(d, start, size, out doff, out classIds, out roots, out objs)) return false;
            foreach (ObjInfo322 o in objs)
            {
                int cid = classIds[o.TypeId];
                if (TypeTree2022Blobs.Get(cid) == null) return false;
                int abs = o.AbsStart(start, doff);
                if (o.Size < 0 || roots[o.TypeId] == null) return false;
                if (cid == 48)
                {
                    ShaderObj322 f = BuildFix(roots[o.TypeId], d, abs, o.RelStart, o.Size,
                                              start, doff, abs);
                    if (f == null) return false;
                    fixes.Add(f);
                    shaderCount++;
                }
                else
                {
                    byte[] nd = ShaderTreeUpgrade331.RemapObject(d, abs, o.RelStart, o.Size,
                                                                 roots[o.TypeId],
                                                                 TypeTree2022Blobs.Root(cid), cid, null);
                    if (nd == null)
                    {
                        Log("[R331] 对象升代失败 cid=" + cid + " size=" + o.Size);
                        return false;
                    }
                    fixes.Add(new ShaderObj322 {
                        FileStart = start,
                        OldFileSize = (int)UnityFSTextureConverter.ReadI64BE(d, start + 24),
                        ObjStart = abs,
                        OldSize = o.Size,
                        NewData = nd
                    });
                }
            }
            return true;
        }

        private static ShaderObj322 BuildFix(TTNode315 root, byte[] d, int baseOff, int alignBase,
                                             int expectSize, int fileStart, int dataOffset, int objAbsStart)
        {
            var fields = new Dictionary<string, int>(StringComparer.Ordinal);
            var gpuTypes = new List<int>();
            var passPlatforms = new List<int>();
            var channelTargets = new List<int>();
            var blobIndexOffs = new List<int>();
            int calc = WalkShaderTree(root, d, baseOff, alignBase, 0, "", fields, gpuTypes, passPlatforms, channelTargets, blobIndexOffs);
            if (calc != expectSize) { Log("[R322-DIAG] walk mismatch calc=" + calc + " expect=" + expectSize); return null; }

            // 以下路径记录的都是对应 vector 的 count 字段偏移；数据从 count+4 开始
            int nameOff, blobCountOff, platCountOff, offCountOff, clenCountOff, dlenCountOff;
            if (!fields.TryGetValue("/m_ParsedForm/m_Name", out nameOff)) { Log("[R322-DIAG] no m_ParsedForm/m_Name"); return null; }
            if (!fields.TryGetValue("/compressedBlob/Array", out blobCountOff)) { Log("[R322-DIAG] no compressedBlob/Array"); return null; }
            if (!fields.TryGetValue("/platforms/Array", out platCountOff)) { Log("[R322-DIAG] no platforms/Array"); return null; }
            if (!fields.TryGetValue("/offsets/Array/[]/Array", out offCountOff)) { Log("[R322-DIAG] no offsets/Array/[]/Array"); return null; }
            if (!fields.TryGetValue("/compressedLengths/Array/[]/Array", out clenCountOff)) { Log("[R322-DIAG] no compressedLengths"); return null; }
            if (!fields.TryGetValue("/decompressedLengths/Array/[]/Array", out dlenCountOff)) { Log("[R322-DIAG] no decompressedLengths"); return null; }

            int nlen = UnityFSTextureConverter.ReadI32LE(d, baseOff + nameOff);
            if (nlen < 1 || nlen > 256 || nameOff + 4 + nlen > expectSize) return null;
            string name = Encoding.UTF8.GetString(d, baseOff + nameOff + 4, nlen);
            int blobLen = UnityFSTextureConverter.ReadI32LE(d, baseOff + blobCountOff);
            int platCount = UnityFSTextureConverter.ReadI32LE(d, baseOff + platCountOff);
            int offCount = UnityFSTextureConverter.ReadI32LE(d, baseOff + offCountOff);
            int clenCount = UnityFSTextureConverter.ReadI32LE(d, baseOff + clenCountOff);
            int dlenCount = UnityFSTextureConverter.ReadI32LE(d, baseOff + dlenCountOff);
            if (blobLen < 0 || blobLen > 8 * 1024 * 1024 || platCount != 1 ||
                offCount != 1 || clenCount != 1 || dlenCount != 1) return null;
            int oldPlatform = UnityFSTextureConverter.ReadI32LE(d, baseOff + platCountOff + 4);
            if (oldPlatform != 4) { Log("[R322-DIAG] platform=" + oldPlatform + " name=" + name); return null; }

            int blobData = blobCountOff + 4;
            if (blobData + blobLen > expectSize) return null;
            int offVal = UnityFSTextureConverter.ReadI32LE(d, baseOff + offCountOff + 4);
            int clen = UnityFSTextureConverter.ReadI32LE(d, baseOff + clenCountOff + 4);
            int dlen = UnityFSTextureConverter.ReadI32LE(d, baseOff + dlenCountOff + 4);
            if (offVal != 0 || clen <= 0 || clen > blobLen || dlen <= 0 || dlen > 64 * 1024 * 1024) return null;

            byte[] raw = Lz4Decompress(d, baseOff + blobData, clen, dlen);
            if (raw == null) { Log("[R322-DIAG] lz4 fail " + name); return null; }

            int[] blobRemap;
            byte[] newBlob;
            try { newBlob = ConvertPlatformBlob(raw, name, out blobRemap); }
            catch (Exception e) { Log("[R322] " + name + " 转换失败: " + e.Message); return null; }
            if (newBlob == null || blobRemap == null) { Log("[R322-DIAG] blob convert null " + name); return null; }
            if (blobIndexOffs.Count == 0 || blobIndexOffs.Count != blobRemap.Length)
            { Log("[R326-DIAG] blobIndex 数量不符 " + name + " tree=" + blobIndexOffs.Count + " blob=" + blobRemap.Length); return null; }
            // TypeTree 在 compressedBlob 之后按对象起点对齐（alignBase），
            // compressedBlob 的 byte 数组长度无需 4 字节补齐；尾部位置按同一对齐基准重算。
            int oldTail = UnityFSTextureConverter.AlignAbs(alignBase, blobData + blobLen);
            int newTail = UnityFSTextureConverter.AlignAbs(alignBase, blobData + newBlob.Length);
            int newSize = newTail + (expectSize - oldTail);
            if (newTail < 0 || oldTail > expectSize || newSize < 0 || newSize > 64 * 1024 * 1024) return null;
            byte[] nd = new byte[newSize];
            Buffer.BlockCopy(d, baseOff, nd, 0, blobData);
            Buffer.BlockCopy(newBlob, 0, nd, blobData, newBlob.Length);
            Buffer.BlockCopy(d, baseOff + oldTail, nd, newTail, expectSize - oldTail);

            // 修正定长字段（均为各 vector 的 count 字段或其值字段）
            UnityFSTextureConverter.WriteI32LE(nd, blobCountOff, newBlob.Length);
            UnityFSTextureConverter.WriteI32LE(nd, platCountOff + 4, PLATFORM_IOS);
            UnityFSTextureConverter.WriteI32LE(nd, offCountOff + 4, 0);
            UnityFSTextureConverter.WriteI32LE(nd, clenCountOff + 4, newBlob.Length);
            UnityFSTextureConverter.WriteI32LE(nd, dlenCountOff + 4, LastRawLength);
            // m_GpuProgramType 是 SInt8（1 字节），必须单字节改写，不能按 int32 写
            foreach (int go in gpuTypes)
            {
                int gt = nd[go];
                int mt = gt <= 16 ? METAL_VS : (gt <= 18 ? METAL_FS : gt);
                if (mt != gt) nd[go] = (byte)mt;
            }
            foreach (int po in passPlatforms)
                if (nd[po] == 4) nd[po] = PLATFORM_IOS;
            // [R325] SerializedSubProgram.m_Channels 的 ShaderBindChannel.target 也是 D3D11 attribute，
            // 必须与 platform blob 内 channels 同步改为 Metal attribute 13+rank，
            // 否则 Unity 报 "Encountered vertex attr 0 (expecting minimum to be 13)" 并拒载全部 GpuProgram。
            int targetIdx = 0;
            foreach (int co in channelTargets)
            {
                int rank = Array.IndexOf(SemOrder, nd[co]);
                if (rank < 0) { Log("[R329] 未知 channel target " + nd[co] + " in " + name); return null; }
                nd[co] = (byte)(13 + targetIdx++);
            }
            // [R326] blob 内每个 GpuProgram 前插入 type=2 cbuffer 参数表，entry 索引整体后移，
            // 对象树 m_BlobIndex 必须同步重映射到新的 type=23/24 entry 索引，否则 Unity 取错条目。
            foreach (int bo in blobIndexOffs)
            {
                int oldIdx = UnityFSTextureConverter.ReadI32LE(nd, bo);
                if (oldIdx < 0 || oldIdx >= blobRemap.Length) return null;
                UnityFSTextureConverter.WriteI32LE(nd, bo, blobRemap[oldIdx]);
            }

            // [R330] 把旧 2020.3 对象树按官方 2022.3 树重排，注册 m_PlayerSubPrograms
            byte[] newRaw = Lz4Decompress(newBlob, 0, newBlob.Length, LastRawLength);
            var cbIdx = new List<int>();
            if (newRaw != null)
            {
                int ec = UnityFSTextureConverter.ReadI32LE(newRaw, 0);
                for (int i = 0; i < ec; i++)
                {
                    int eo = UnityFSTextureConverter.ReadI32LE(newRaw, 4 + 12 * i);
                    if (eo > 0 && eo + 8 <= newRaw.Length &&
                        UnityFSTextureConverter.ReadI32LE(newRaw, eo + 4) == 2) cbIdx.Add(i);
                }
            }
            byte[] upgraded = ShaderTreeUpgrade330.Remap(nd, 0, 0, nd.Length, root, cbIdx);
            if (upgraded == null) { Log("[R330] 对象树升代失败 " + name); return null; }
            nd = upgraded;

            return new ShaderObj322 {
                FileStart = fileStart,
                OldFileSize = (int)(UnityFSTextureConverter.ReadI64BE(d, fileStart + 24)),
                ObjStart = objAbsStart,
                OldSize = expectSize,
                Name = name,
                BlobCountOff = blobCountOff, PlatformOff = platCountOff + 4,
                OffsetsOff = offCountOff + 4, CLenOff = clenCountOff + 4, DLenOff = dlenCountOff + 4,
                GpuTypeOffs = gpuTypes, PassPlatformOffs = passPlatforms,
                BlobIndexOffs = blobIndexOffs,
                NewData = nd
            };
        }

        private static int WalkShaderTree(TTNode315 n, byte[] d, int baseOff, int alignBase, int pos, string path,
                                          Dictionary<string, int> fields, List<int> gpuTypes, List<int> passPlatforms,
                                          List<int> channelTargets, List<int> blobIndexOffs)
        {
            int start = pos;
            string t = n.Type;
            if (t == "string")
            {
                int ln = UnityFSTextureConverter.ReadI32LE(d, baseOff + pos);
                if (ln < 0 || ln > 1 << 20) return -1;
                pos += 4 + ln;
                pos = UnityFSTextureConverter.AlignAbs(alignBase, pos);
            }
            else if (t == "Array" && n.Children.Count >= 2)
            {
                int count = UnityFSTextureConverter.ReadI32LE(d, baseOff + pos);
                pos += 4;
                if (count < 0 || count > 100000) return -1;
                TTNode315 elem = n.Children[1];
                int es = UnityFSTextureConverter.FixedSize(elem);
                // ShaderBindChannel 是定长 2 字节结构，但内部含 target 字段，必须逐元素递归
                if (es > 0 && elem.Type != "ShaderBindChannel") pos += count * es;
                else for (int i = 0; i < count; i++)
                    {
                        pos = WalkShaderTree(elem, d, baseOff, alignBase, pos, path + "/[]", fields, gpuTypes, passPlatforms, channelTargets, blobIndexOffs);
                        if (pos < 0) return -1;
                    }
            }
            else if (n.Children.Count > 0)
            {
                foreach (TTNode315 c in n.Children)
                {
                    pos = WalkShaderTree(c, d, baseOff, alignBase, pos, path + "/" + c.Name, fields, gpuTypes, passPlatforms, channelTargets, blobIndexOffs);
                    if (pos < 0) return -1;
                }
            }
            else pos += UnityFSTextureConverter.FixedSize(n);

            if (pos < 0) return -1;
            if (path.EndsWith("/m_Channels/m_Channels/Array/[]/target")) channelTargets.Add(start);
            if (path.EndsWith("/m_BlobIndex")) blobIndexOffs.Add(start);
            if (path.EndsWith("/m_GpuProgramType")) gpuTypes.Add(start);
            if (path.EndsWith("/m_Platforms/Array"))
            {
                int cnt = UnityFSTextureConverter.ReadI32LE(d, baseOff + start);
                if (cnt > 0 && cnt <= 64 && start + 4 + cnt <= expectLimit(d, baseOff))
                    for (int i = 0; i < cnt; i++)
                        if (d[baseOff + start + 4 + i] == 4) passPlatforms.Add(start + 4 + i);
            }
            if (path.Length > 0 && path[0] == '/') fields[path] = start;
            if ((n.Meta & 0x4000) != 0) pos = UnityFSTextureConverter.AlignAbs(alignBase, pos);
            return pos;
        }

        private static int expectLimit(byte[] d, int baseOff) { return d.Length - baseOff; }

        // [R326] iOS Metal 参数表（type=2）与 MSL struct 字段布局
        private sealed class MslBuf326
        {
            public int Size;
            public Dictionary<string, int> Fields = new Dictionary<string, int>(StringComparer.Ordinal);
        }

        private sealed class WinParam326
        {
            public string Name;
            public int Type, Rows, Cols, Matrix, Array, Offset;
        }

        private sealed class WinCbuffer326
        {
            public string Name;
            public int Size;
            public List<WinParam326> Params = new List<WinParam326>();
        }

        private static int Align4(int v) { return (v + 3) & ~3; }

        private static string ReadCstr(byte[] d, int p)
        {
            int n = Read32(d, p); p += 4;
            if (n < 0 || n > 1 << 20 || p + n > d.Length) throw new FormatException("bad string len");
            return Encoding.UTF8.GetString(d, p, n);
        }

        private static int WriteCstr(byte[] d, int p, string s)
        {
            byte[] b = Encoding.UTF8.GetBytes(s);
            Write32(d, p, b.Length); p += 4;
            Buffer.BlockCopy(b, 0, d, p, b.Length);
            return p + Align4(b.Length);
        }

        private static int MslScalarSize(string t)
        {
            switch (t)
            {
                case "float": case "half": case "int": case "uint": case "bool": return 4;
                case "float2": case "half2": case "int2": case "uint2": return 8;
                case "float3": case "half3": case "int3": case "uint3": return 16;
                case "float4": case "half4": case "int4": case "uint4": return 16;
                case "float4x4": case "half4x4": return 64;
                default: return 16;
            }
        }

        // 解析 HLSLcc 生成的 MSL 中 struct <Buffer>_Type 的字段偏移，
        // 供 type=2 cbuffer 参数表精确复用（offset 与 MSL 逐字段一致，零伪造）。
        private static Dictionary<string, MslBuf326> ParseMslBuffers(byte[] msl)
        {
            var res = new Dictionary<string, MslBuf326>(StringComparer.Ordinal);
            string text = Encoding.UTF8.GetString(msl);
            string[] lines = text.Replace("\r", "").Split('\n');
            MslBuf326 cur = null;
            foreach (string rawLine in lines)
            {
                string line = rawLine.Trim();
                if (cur == null)
                {
                    if (!line.StartsWith("struct ") || !line.EndsWith("_Type", StringComparison.Ordinal)) continue;
                    string nm = line.Substring(7, line.Length - 12).Trim();
                    cur = new MslBuf326();
                    res[nm] = cur;
                    continue;
                }
                if (line.StartsWith("}")) { cur = null; continue; }
                if (line.Length == 0 || line.StartsWith("//")) continue;
                int semi = line.IndexOf(';');
                if (semi >= 0) line = line.Substring(0, semi).Trim();
                int brk = line.IndexOf("[[", StringComparison.Ordinal);
                if (brk >= 0) line = line.Substring(0, brk).Trim();
                string[] parts = line.Split(new char[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length < 2) continue;
                string ty = parts[0], fld = parts[1];
                int arr = 1;
                int lb = fld.IndexOf('[');
                if (lb >= 0)
                {
                    int rb = fld.IndexOf(']', lb);
                    if (rb > lb)
                    {
                        int n;
                        if (int.TryParse(fld.Substring(lb + 1, rb - lb - 1), out n) && n > 0) arr = n;
                        fld = fld.Substring(0, lb);
                    }
                }
                int sz = MslScalarSize(ty);
                int al = sz < 16 ? sz : 16;
                cur.Size = (cur.Size + al - 1) / al * al;
                if (!fld.StartsWith("_pad", StringComparison.Ordinal))
                    cur.Fields[fld] = cur.Size;
                cur.Size += sz * arr;
            }
            foreach (MslBuf326 b in res.Values) b.Size = Align4((b.Size + 15) & ~15);
            return res;
        }

        // iOS 202012090 type=2 cbuffer 参数表：
        // version,type=2,stats[4],string name,int32 size,int32 nParams,
        // { string name, int32 type,rows,cols,matrix,array,offset } * nParams, int32[2] tail
        private static byte[] BuildCbufferEntry326(string name, int size, List<WinParam326> pars,
                                                   Dictionary<string, int> mslFields)
        {
            // HLSLcc 会剔除 DXBC 中声明但 MSL 未实际引用的 uniform；
            // 只保留 MSL struct 中真实存在的参数，保证 cbuffer 参数表与 MSL 精确一致。
            var usedPars = new List<WinParam326>(pars.Count);
            var offs = new List<int>(pars.Count);
            foreach (WinParam326 par in pars)
            {
                int mo;
                if (!mslFields.TryGetValue(par.Name, out mo)) continue;
                usedPars.Add(par);
                offs.Add(mo);
            }
            byte[] nb = Encoding.UTF8.GetBytes(name);
            int len = 24 + 4 + Align4(nb.Length) + 8 + 8;
            foreach (WinParam326 par in usedPars)
                len += 4 + Align4(Encoding.UTF8.GetBytes(par.Name).Length) + 24;
            byte[] e = new byte[len];
            Write32(e, 0, VERSION_IOS);
            Write32(e, 4, 2);
            int q = 24;
            q = WriteCstr(e, q, name);
            Write32(e, q, size); q += 4;
            Write32(e, q, usedPars.Count); q += 4;
            for (int i = 0; i < usedPars.Count; i++)
            {
                WinParam326 par = usedPars[i];
                q = WriteCstr(e, q, par.Name);
                Write32(e, q, par.Type); q += 4;
                Write32(e, q, par.Rows); q += 4;
                Write32(e, q, par.Cols); q += 4;
                Write32(e, q, par.Matrix); q += 4;
                Write32(e, q, par.Array); q += 4;
                Write32(e, q, offs[i]); q += 4;
            }
            return q + 8 == len ? e : null;
        }

        // 平台 blob: int32 count; {int32 off,len,seg}*count; type=2 cbuffer 表 + type=23/24 程序...
        internal static byte[] ConvertPlatformBlob(byte[] raw, string shaderName, out int[] remap)
        {
            remap = null;
            int cnt = Read32(raw, 0);
            if (cnt <= 0 || cnt > 1024 || 4 + cnt * 12 > raw.Length) return null;
            var entries = new int[cnt * 3];
            for (int i = 0; i < cnt * 3; i++) entries[i] = Read32(raw, 4 + i * 4);
            var outEntries = new List<byte[]>(cnt * 3);
            remap = new int[cnt];
            for (int i = 0; i < cnt; i++)
            {
                int off = entries[i * 3], len = entries[i * 3 + 1];
                if (off < 0 || len < 32 || off + len > raw.Length) return null;
                var cbEntries = new List<byte[]>();
                byte[] sub = ConvertSubprogram(raw, off, len, shaderName, i, cbEntries);
                if (sub == null) return null;
                foreach (byte[] cb in cbEntries) outEntries.Add(cb);
                remap[i] = outEntries.Count;
                outEntries.Add(sub);
            }
            int n = outEntries.Count;
            int head = 4 + 12 * n;
            int total = head;
            foreach (byte[] s in outEntries) total += s.Length;
            byte[] blob = new byte[total];
            Write32(blob, 0, n);
            int pos = head;
            for (int i = 0; i < n; i++)
            {
                Write32(blob, 4 + i * 12, pos);
                Write32(blob, 4 + i * 12 + 4, outEntries[i].Length);
                Write32(blob, 4 + i * 12 + 8, 0);
                Buffer.BlockCopy(outEntries[i], 0, blob, pos, outEntries[i].Length);
                pos += outEntries[i].Length;
            }
            LastRawLength = blob.Length;
            return Lz4Compress(blob);
        }

        internal static int LastRawLength;

        // Windows ShaderSubProgram (201806140): version,type,stats[4],nKeywords,keywords[],
        // nLocalKeywords,localKeywords[], codeLen,code[], sourceMap,channels[], cbuffers[], bindings[]
        private static byte[] ConvertSubprogram(byte[] raw, int off, int len, string shaderName, int subIndex,
                                                List<byte[]> cbEntries)
        {
            int p = off, end = off + len;
            int version = Read32(raw, p); p += 4;
            int winType = Read32(raw, p); p += 4;
            int[] stats = new int[4];
            for (int i = 0; i < 4; i++) { stats[i] = Read32(raw, p); p += 4; }
            int nkw = Read32(raw, p); p += 4;
            for (int i = 0; i < nkw; i++) p = SkipString(raw, p);
            if (version >= 201806140 && version < 202012090)
            {
                int nlkw = Read32(raw, p); p += 4;
                for (int i = 0; i < nlkw; i++) p = SkipString(raw, p);
            }
            int codeLen = Read32(raw, p); p += 4;
            p += (codeLen + 3) & ~3;
            int sourceMap = 0;
            if (version == 201806140) { sourceMap = Read32(raw, p); p += 4; }
            int nchan = Read32(raw, p); p += 4;
            var chans = new List<int[]>(nchan);
            for (int i = 0; i < nchan; i++)
            {
                int s = Read32(raw, p), t = Read32(raw, p + 4); p += 8;
                int rank = Array.IndexOf(SemOrder, t);
                if (rank < 0) return null; // 未知语义，绝不伪造
                // [R329] 真实 iOS Metal attribute 按 channel 顺序连续编号 13,14,15...
                chans.Add(new int[] { s, 13 + chans.Count });
            }
            int mt = winType <= 16 ? METAL_VS : (winType <= 18 ? METAL_FS : -1);
            if (mt < 0) return null;

            // 解析 Windows cbuffer 表（首个空 cbuffer 是无名占位组，跳过）
            var cbs = new List<WinCbuffer326>();
            int ncb = Read32(raw, p); p += 4;
            for (int i = 0; i < ncb; i++)
            {
                string cbName = ReadCstr(raw, p); p = SkipString(raw, p);
                int cbSize = Read32(raw, p); p += 4;
                int npar = Read32(raw, p); p += 4;
                var parList = new List<WinParam326>(npar);
                for (int j = 0; j < npar; j++)
                {
                    var par = new WinParam326();
                    par.Name = ReadCstr(raw, p); p = SkipString(raw, p);
                    par.Type = Read32(raw, p); par.Rows = Read32(raw, p + 4);
                    par.Cols = Read32(raw, p + 8); par.Matrix = Read32(raw, p + 12);
                    par.Array = Read32(raw, p + 16); par.Offset = Read32(raw, p + 20); p += 24;
                    parList.Add(par);
                }
                p += 4; // structParamCount
                if (cbName.Length > 0) cbs.Add(new WinCbuffer326 { Name = cbName, Size = cbSize, Params = parList });
            }
            int nbind = Read32(raw, p); p += 4;
            for (int i = 0; i < nbind; i++)
            {
                p = SkipString(raw, p);
                int kind = Read32(raw, p);
                p += 12 + (kind == 0 ? 4 : 0);
            }
            if (p > end) return null;

            byte[] msl = ShaderMslData.Get(shaderName, subIndex);
            if (msl == null) return null;
            var mslBufs = ParseMslBuffers(msl);
            string globalsName = mt == METAL_VS ? "VGlobals" : "FGlobals";
            // [R329] Unity 2020.3 iOS Metal 全部合并为单一 VGlobals / FGlobals cbuffer，
            // 参数偏移取自合并后 MSL struct（与真实 iOS 内置 shader 布局一致）。
            MslBuf326 mb;
            if (mslBufs.TryGetValue(globalsName, out mb))
            {
                var merged = new List<WinParam326>();
                var seen = new HashSet<string>(StringComparer.Ordinal);
                foreach (WinCbuffer326 cb in cbs)
                    foreach (WinParam326 par in cb.Params)
                        if (mb.Fields.ContainsKey(par.Name) && seen.Add(par.Name)) merged.Add(par);
                byte[] ce = BuildCbufferEntry326(globalsName, mb.Size, merged, mb.Fields);
                if (ce == null) return null;
                cbEntries.Add(ce);
            }

            int mslLen = msl.Length;
            if (mslLen == 0 || msl[mslLen - 1] != 0) mslLen++;
            mslLen = (mslLen + 3) & ~3;
            int codeTotal = CodeHead.Length + mslLen;
            int outLen = 4 + 4 + 16 + 4 + 4 + ((codeTotal + 3) & ~3) + 4 + 4 + chans.Count * 8;
            byte[] o = new byte[outLen];
            int q = 0;
            Write32(o, q, VERSION_IOS); q += 4;
            Write32(o, q, mt); q += 4;
            // 真实 iOS 202012090 GpuProgram 的 stats[4] 恒为 0（不从 Windows 201806140 继承）
            for (int i = 0; i < 4; i++) { Write32(o, q, 0); q += 4; }
            Write32(o, q, 0); q += 4; // nKeywords
            Write32(o, q, codeTotal); q += 4;
            Buffer.BlockCopy(CodeHead, 0, o, q, CodeHead.Length); q += CodeHead.Length;
            Buffer.BlockCopy(msl, 0, o, q, Math.Min(msl.Length, mslLen)); q += mslLen;
            Write32(o, q, sourceMap); q += 4;
            Write32(o, q, chans.Count); q += 4;
            foreach (int[] c in chans)
            {
                Write32(o, q, c[0]); q += 4;
                Write32(o, q, c[1]); q += 4;
            }
            if (q != outLen) return null;
            return o;
        }

        private static int SkipString(byte[] d, int p)
        {
            int n = Read32(d, p); p += 4;
            if (n < 0 || n > 1 << 20) throw new FormatException("bad string len");
            p += n;
            return (p + 3) & ~3;
        }

        private static int Read32(byte[] d, int p)
        {
            return d[p] | (d[p + 1] << 8) | (d[p + 2] << 16) | (d[p + 3] << 24);
        }

        private static void Write32(byte[] d, int p, int v)
        {
            d[p] = (byte)v; d[p + 1] = (byte)(v >> 8); d[p + 2] = (byte)(v >> 16); d[p + 3] = (byte)(v >> 24);
        }

        private static byte[] Lz4Decompress(byte[] src, int off, int compSize, int expectSize)
        {
            byte[] dst = expectSize > 0 ? new byte[expectSize] : new byte[16 * 1024 * 1024];
            int ip = off, ipEnd = off + compSize, op = 0;
            while (ip < ipEnd)
            {
                int token = src[ip++];
                int lit = token >> 4;
                if (lit == 15) { int b; do { b = src[ip++]; lit += b; } while (b == 255); }
                if (op + lit > dst.Length) Array.Resize(ref dst, op + lit + 1024);
                Buffer.BlockCopy(src, ip, dst, op, lit); ip += lit; op += lit;
                if (ip >= ipEnd) break;
                int matchOff = src[ip] | (src[ip + 1] << 8); ip += 2;
                int matchLen = (token & 15) + 4;
                if ((token & 15) == 15) { int b; do { b = src[ip++]; matchLen += b; } while (b == 255); }
                int refPos = op - matchOff;
                if (refPos < 0 || op + matchLen > dst.Length) Array.Resize(ref dst, op + matchLen + 1024);
                for (int i = 0; i < matchLen; i++) dst[op + i] = dst[refPos + i];
                op += matchLen;
            }
            if (expectSize > 0 && op != expectSize) return null;
            if (expectSize < 0) Array.Resize(ref dst, op);
            return dst;
        }

        // 标准 LZ4 block 压缩（无 size 前缀），Unity LZ4 解压器直接识别
        private static byte[] Lz4Compress(byte[] src)
        {
            const int HASH_SIZE = 1 << 16;
            int[] table = new int[HASH_SIZE];
            for (int i = 0; i < HASH_SIZE; i++) table[i] = -1;
            var outBuf = new MemoryStream(src.Length + src.Length / 8 + 64);
            int ip = 0, anchor = 0;
            int Hash(int pos) { uint v = (uint)(src[pos] | (src[pos + 1] << 8) | (src[pos + 2] << 16) | (src[pos + 3] << 24)); return (int)((v * 2654435761u) >> 16); }
            while (ip + 12 <= src.Length)
            {
                int h = Hash(ip);
                int m = table[h];
                table[h] = ip;
                if (m < 0 || ip - m > 65535 || src[m] != src[ip] || src[m + 1] != src[ip + 1] ||
                    src[m + 2] != src[ip + 2] || src[m + 3] != src[ip + 3]) { ip++; continue; }
                int lit = ip - anchor;
                int ml = 4;
                // LZ4 block 末尾必须保留至少 5 字节字面量
                while (ip + ml < src.Length - 5 && src[m + ml] == src[ip + ml]) ml++;
                int token = (lit >= 15 ? 15 : lit) << 4 | (ml - 4 >= 15 ? 15 : ml - 4);
                outBuf.WriteByte((byte)token);
                if (lit >= 15) { int r = lit - 15; while (r >= 255) { outBuf.WriteByte(255); r -= 255; } outBuf.WriteByte((byte)r); }
                outBuf.Write(src, anchor, lit);
                int offset = ip - m;
                outBuf.WriteByte((byte)offset); outBuf.WriteByte((byte)(offset >> 8));
                int rem = ml - 4 - 15;
                if (ml - 4 >= 15) { while (rem >= 255) { outBuf.WriteByte(255); rem -= 255; } outBuf.WriteByte((byte)rem); }
                ip += ml;
                anchor = ip;
            }
            int lastLit = src.Length - anchor;
            outBuf.WriteByte((byte)((lastLit >= 15 ? 15 : lastLit) << 4));
            if (lastLit >= 15) { int r = lastLit - 15; while (r >= 255) { outBuf.WriteByte(255); r -= 255; } outBuf.WriteByte((byte)r); }
            outBuf.Write(src, anchor, lastLit);
            return outBuf.ToArray();
        }
    }
}
