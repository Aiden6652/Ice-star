// [R331] 整份 SerializedFile 精确升代 Unity 2020.3.22f1 -> 2022.3.44f1
//
// R330b/R330c 真机仍报 "Unknown error occurred while loading archive:/CAB-..." +
// "can't be loaded because it was not built with the right version or build target"：
// 同一 SerializedFile 内混用两代 TypeTree（节点版本 1/3、公共字符串表 vs 自包含 StringBuffer）
// 与两代对象布局，2022.3 反序列化器无法自洽解析。
//
// R331 将 10 个 class 的 TypeTree 全部换成官方 2022.3.44f1 ReleaseRootNode 树，
// 全部 1152 个对象按官方新树精确重写（旧字段按路径逐字节搬运，新增字段填 0/空，
// 改名/改型字段显式映射），版本串与 UnityFS header 同步升 2022.3.44f1。
// .resS/.resource 零改动，非 shader 对象语义零损失。
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace IceInEx
{
    internal static class TypeTree2022Blobs
    {
        private static readonly Dictionary<int, string> Encoded = new Dictionary<int, string>
        {
            [4] =
                "H4sIAGxIOWsC/4WSzU7CQBDHhw8VEQW/P06+gAcj8WAMATUajIlVDFezwjbUlF2zXT8gMeEFfAFv3jl58RG8ePV5dFomUGibbjP5" +
                "Z+Y3nZnNzhYA/KIlYXCyaH94PKcHw5PAL4+6jZbzfIAK+HkSdlB30dJUb5IfUCyDlgrwBJyj1tEKVGPQbfS/iWoTm4rggvh0BH8g" +
                "PhPBFfFMgCdAo77S/Wdj5svGzDcXM18uov8bsXk3WI7uvxDTPx/TvxDS/x31g/Zj0X2/3vj79lH7xJdcXvbzlLcfn1R/OfD+KfhC" +
                "/ab7rQR4emy/VkO4f7/WQvbLrf9D9ddph6P2dyOE++tvTvAbxYRjStWGI+ZwMAytDs9Ym1/e3fOGLkH7duSBJTQGTi2bV0+gVhV6" +
                "v4i+wXQL/atHprkSlhQmBi9kg9nXUjONATBtyTS8QAe68Ax1rCXV3jDNkI7lpZFfQ+Pw5GVh7Lhl2U3FBVSUYh1wrC7NOZy9BE2m" +
                "mTsajsIV/AM+nBk5HQQAAA==",
            [213] =
                "H4sIAGxIOWsC/4WXa2wUVRSAzz66RS1aBRTxQVVU8IHd3YqAiO22FBYslD5ARB7T3dnd0e3MOjPb7oLY4hsRUUQRXyCiJv7gj4n8" +
                "MFFiTPxljImJkpDoDxL9odEfJvLDRM+de8bu9N6b2c3NfXwz55x7zrn3zv0IAM7FACLAf81Y/sWf15mE/38R/LdgPYs4ez4yOaOB" +
                "R2Ee1vOIR9lYZyOPQRvWC7DEscS8sSBfhPVi4LbEp/Eo9tJYL8PSiqUJgj+mvxPrXno3oeBriDcr+FriMxS8n/hFAo/AZqx30rsX" +
                "e6NtSvsuUXDfvhaBR8DA2qb5zwyRf2mI/MsUfDfxVgXfQ/xyiX2MTxC/QuGfg+SfWSH2zw6xf45E/xGsTxK/UqL/FNafUH5dxQY7" +
                "g/wLrL/CMpfK9Ph/j/VZ8s3VAo95+n8i/fMU/Bfi1yj4H8SvVfC/iV8nsY8t2kSE+/d6yfxnIpsd4etzvrC+g+vX8+wZUK7fGyT2" +
                "tdD6Ze/fKMiPB+Tf5O0PjbwpIH8BTO1JPm/cH24WeATacCAV4WvnFiG+UU9+Z4TLv9UbmxT8lyX/LZzGY9gbQJYj/y0S/BOFErIa" +
                "6b9N4p9G/bcL+mMB/XdI7GPyJ0n+nSHyF4fIv0sin+XHAZpfuxC/WCB+SWH+8UD8UoJ9cTgWmcqPtCC/KeC/DuH9RGB+dwv2JwLz" +
                "WyLwJk/upzS/ewT7E4H5LRXyszkwv2VC/jUH8nO5wLl/PyP993rnp9q/KwT9Qf/eN01+FEe/Jv+y2K2UrB+2f3xL/rtfwc8S75Rw" +
                "pv888S7F+78Tzyj4BeLdCh6Pct4j4a3I5kT53rxK4AmYj2xhlOdPrzfWFohP4/myWsH982WNgvvnY1bgXH+S9K8N0b8uRP8DIfr7" +
                "BM7za3mU58/6kPzaEJJf/YJ/47AmOpXfG6fxGOpfj3wL6R+Q6GfxLVB8BwX5Mc9+l94fEt4Pnh/DIefHJkn+TJD9jG+W5A+b3/4o" +
                "H39QwQ8R36LgR4k/pODHiW+VzP9jZKdp/g+HxGdbSHy2K/afL0n+DjZ2Rp0fO0P0axL935B+9tqIxP9s/EeKf07BzxHPK/jPxHUF" +
                "P0+8oOC/Ei8q+G/ESwr+J3FDwf8i/oiCXyD+qIL/Q7ys4OzixPiogseJmwo+g7il4C3EKwreSvwxBZ9N3BbOp6h3f5sb49/PjuT7" +
                "pXF/dBXc3x+rCu7f38YU3L+/jUu+n9mesCDGvx9qwv0iaF9dwX37dknuL0z+EpK/O0T+4yHy90jks/21l/z/hGR+LGcHyP8TIfon" +
                "Q/TvVXD/fHpSwf3741OK+912sv9pxf3FjvH96ZmQ+8uzIfeX5yT5MbPh+/T5kPvLPuF+ETx/XhDkN3nxX0z33/3C/BMB/7+o4L7/" +
                "D0juv8z+veSfl0L8czDEPy9L/LMvNuWfVyT+afy+PiTIbwrof1U4XxIB/Ycl52fj9/VrkvOH6T9M8389RP+REP1vhOg/KtHPvv+O" +
                "xvj335tCfJoC8X1Lwf34vq3g/vp6R+BxOIG6T9H6fjdE/7EQ/cdD9L+n4P76PiGxj/HTtL7fl9wP2dOfEz85jXv3G2TfEf9Asr5Y" +
                "TH8g/uG0+AxWbMPVIaM5OjiubZhFGN2xXhvVocu2tToYpguOsUuHXEmzIa+5GgzoObeAT7EaCmVLc/FUqMO4kXdLUNKNYsmFTcgs" +
                "O8Ue21AoOLo/0sFGMpad1208Csax02/U9LIzZA2bhut4/THLharpGEVTz7cx/aM7VtVcu5rXYcSyytjNOv1WuV60TKhohu2ZYqLE" +
                "HrRunV6H1cPZHigYtuN6Bm9t38brJNUpqtPbYDBruks6wNFzlpmHMc9GlNflljVnSCs60N/v2iu4k7zBlUgbutjrNco66kPLNbeE" +
                "DU6nLGLm9XA5Q3rNrdp6qmcluLwJWrlS0miczNDsOg04MOiPcKn+gyYLEBpSHenTnRJ7jrf4rDN1jKiB+mvdVhX951oVq2wV6zCC" +
                "Ud6k26ibP0jtMa/iz3Z1ZTJQtnJa2WvxqKVZ1Lp109VtHgzdi0qWqchUCwUcHkZHLgUukGYt6XAdKKukmSaGHaiRNQsWSz9dGwWL" +
                "50vBskcxs/LGqI65gKEeqlf0su44JJBVgywxMZ9wrhULE7hPwwyuddQwy/T2dixJLCksadCT2E9iP4n9JPZT2E9hP4X9FPbT2E9j" +
                "P439dNqPj5fjDW1KZo3FvqGPxcWl4wxo41AdG7I102H2Q94aNx30pd5XLbtGpWx4Duwv1R0j5wyWtIpnvmWyCHoBZm0oVo084IQM" +
                "l817Y1VDv5vYLIBtuZo3WNbNIq62imZjKLJ56MYA2wOrM12QYy2wiyMa/Ae25VqIxBgAAA==",
            [1] =
                "H4sIAGxIOWsC/22QO0/DMBSFT/qiUF4bK1InBgYQ6oRQy1OREESCzpWbWq1RkyDHVC1TF0Y2NhY2JhZ2fhucBCtq2t7o6Pjez9fx" +
                "9RaAH6qC/6hRv4w0mSILh982fcdyh96apiXLC6jT65YXEt6c5UXs0fepElVMOPL8kN6k1u2ePC/hgt62vLzAy+n5HdtbWcIH9Iiq" +
                "UisL3MGY/mL7q8hHwl/pb3a+1YX3yc+/ltSaszw/fy2t5fm7nd+xMzpz//+gf1LJ224sud8X/dv2bc7xKxHI2+6D9A1ORSwx4irS" +
                "CDpnUfAYhTI0aGktJlBcxepZIgOeUBo9YQQ8z+jjrH4CP+sNOpdqKN1z3LmhaRwx94QZMH8KY9UPZW9XpbuuxURqxEarsM/0hreC" +
                "PxAabfYdNFi6F310o2jIpRu3fKNGEn859ZsQpQIAAA==",
            [28] =
                "H4sIAGxIOWsC/4WUPVATQRSA311QFEXwDxVFUUD8wX8HLYFkwMwAMgSkzGySTbLj3e3N3kbFRgpnbKnsrCytqG2csbRxxtLWwtZO" +
                "K3179xJy3N24yc3Lvm/f2/d3uQ0AJRsAv+Hqw+cvrnCzBZ1l4WcA5RBxy+i2DnRxG0ZQjhA3/qyZbp6DMZST+PTgkwt1cT6F8k74" +
                "OzoT51ZoP01sH8SX4UsoV8l+fwavE+81yhlI+H9F/s3Ng5Dkb4gfTOHbKN8R78uw3yF+KIN/In6Y4tzLvxLvT7E3+X0nuyMZ+f8k" +
                "PpDi3/A/pB9MqY+x6bei/h5NzEe8/8fC/kNm/48n7o/3/0RGfONWpD+Z0b8HVuR/KIOvEj+VUf8y8dN77rdxp1Dx2orYmUR97dD+" +
                "LdkPZ/D3xM+m8A/Idoify7D/SHwkg38mfj6DfyF+IWU+DP9GfDSD/yB+MYX/Qvab5uPSf+ZjLNGf+HyMJ/znoNfenY+JlPv7kQ/b" +
                "kf/LifmzY/4nE/Nlx/xfSen/BPJ75P9qSn4zyBbs6L/jWkr9t7vuv57Czfu1TP6nEv5zsfrdSOTXE8vvZiK/ntj7dWsPX+MvdEvx" +
                "uwWYYwGHQCvhNcAtLzOXw6xSbBOEpyEQLzlUm0xBjWmGfF6qKq/NM8epsOpT3LlMQ0VKB1lBPveCKnN4G6OuGMw6fpPlm8zzuPPY" +
                "10J6zBzeEDXdRPmIi0ZTQ8sLRMPjtVFzq1vOS9d3uOZFlzV4yQThlpeEH5QwTt/nNdxSBhRCiPOyFVoXg1XOaqzi8HCzoviKklUe" +
                "BKFhseFJxfG4y/xF4Qoybu8WlGz5YRncMl7HmYuViXiQolpRQiqhN41jE2w7BgqvIFyOqUkPFhZJVeJao32we6hLMy8czdWSrJnr" +
                "Zz0RSKg7sp3gnGDm0IZi/jrJJyQ3UC6aUmJQnZrkpSNVyWdVDs94VUuFuhWH6ToemHNkBdaLnn4Ia5s+d7A8BdNjYbIYDdvdybXo" +
                "1WUn9/CUMZy+D7JeD7gGn2Ev/wEC+6MKWwgAAA==",
            [83] =
                "H4sIAGxIOWsC/3WSzU7bQBDHxyF8FkhLKbQHJCQOXLggEGeSoEiRUItqkHpDG3uSrLB3092NaBAHnqAP0EfoO/Qdeu8r9N5jGa+H" +
                "4tTx2quZnd/O7Kz/fgsAxwEAvX6s0PxLwy8e4N8I6GmQ3WKe7Q8elgq8Bjtkd5jXsthpkc/BHtl9mnWacz42zQ/IHkLeS73EA59/" +
                "wmwepscTbzJfqODnzBcr+CfmSzP4kKxivjyD35K95/5XKvhX5i+y4Gn5/G9cf7Ui/zvnr1XwH8zXK/hP5o0Z5/8i+5v1e1nSv+Zz" +
                "/jB/5fWHKf2K+m94/Yu8PqX/a3j+5554Uf/NEq/5wHKQa/NmBt+gwDvmWyWef9/dID9/+7/7N8ex1O1EjqAlLIJ1RqoBpNfvRYrQ" +
                "NEZMQCoHVt4hRENhIBZOED/XIr6cjJDc9lAohYklt2Pw8xhVNCG/JZ29QBOKdJQg9BMtXJaHauCG0NM6oVXXXhoR3aDpaJN63kx7" +
                "0molI/LDcc/qsYq7KsYvtL4wSFVi3/LZcxtd1aIaA5Nt9ScMRDQ5OoPQGaRbxB+Rqpgoa7XghrnTkQmG2eXS6w/9vkUHV13lTo6z" +
                "HXm4rdORQWulVtzlI1MCki88BAAA",
            [212] =
                "H4sIAGxIOWsC/4WWTWwbRRTH364DtBAolFJo+UqBfkD4agimQHHsJG2J1MgmTkJ7IRrvju2l650wu07qniI4IXFCgCpO3Cpx5oCQ" +
                "UI89FAlVCDj2gBASx4pTOcCbmeeP7e7Ia43G834zb97835u1FwHAKwA4YJ492P7DRw92YPA4+NmH/WFsk2DmV2CUuzCDfRHbBDY3" +
                "h89hfxrbLmyFDHegiv0q+Z6AYUx9/gH2PtnvgvTT55L43ZB20OefkPkeC/+SzLu0cSfDvyW+27L/D8TvtfCfiN9n4X8Qn7Twf4jf" +
                "D2kBFd+NYL9jtHsgZ73KzzTxPTm8hOyUY3L3oLbtZPga8YdyeIis65i1e7Xtm1T+P0P2Oe3/sIV/QXyfhX9F/BELv0x8f4ab+L6m" +
                "+B4dE99jY+I7MCa+g2Piezwnvu+RXXXM/XsCbVM76ftzHdl14k8qXh7lBZ3fG+T/KcUhzX9D9qdjauvpDJ9I3V/FDqXyO5G6v4cy" +
                "3IG/0fdt2v+ZzP11df1MuqZ+nrXwA8Sfy7n/RxAUXRP/4Zz1o/EfydRn+v1zNKd+lf93yf+xzP1I+39+jP8Xcvyrml4n/9PKWLb7" +
                "f3GM/5dy/Kv1H7lm/cs5/GNkn5K+r+Toq/hl4q8qWznNryD4juI/PkafmTHxv5YT34/o+5pr7ues1mcqc39+pvO9rm1ZfoN40cJ/" +
                "If6Ghf9K/ESGm9+n312j25s570/FbxJ/K5Nfk5+/yP/bOetvIfvXNfqc1NYp6/vpHQvvv59KGe5o7hYMn7P8PhwkXracb7ow/O13" +
                "ytn6m6P18xb/7xFfuOMPRn1TBglf4ZHPJZcwz2IOtVoiT55hHV5tfMi9pASdjeEIgihBw+kg5EuLUF+KkuIsjmssaeO4IUSIo1MR" +
                "a4TchzXEJ3C8wOKk3ma+2I5xtMI9HmzxoWGxF7FO4FU9L+z6nKOlnrAk8MwMtRhD62wsiyQQ0ToGIaRadjZotZOaFA2+FrMW156b" +
                "IWKclTaz3qpkXhC1loU/YuA4y+N+V7IQulEctCLuT5nzGUVwxVnW43KZxRcGRi5rMhAoW0+f73ixH0qHbS7hhIt3jul4YCKfbY7w" +
                "1SDEParNZswTaIaCJXARenAJti2T+r62tC8lCkNxAhbGUJGS9SAOLlEG+6QEPksYGEnnWeK1l6KmGIg8tDQDiWnqNpZ53IbY9Aui" +
                "i3pof6hYFDeF7JTSa1eEUIppxSuR19ZhDXOzLsIuFs8WlzLQ4teFTPrCUglpDUftw2FVouQmAFOrenf9DRZEKOTKmfmKKjH1Hf+G" +
                "tqABTBVoGGyeo/68qjHJtnX2TRZmVBbqSqvORsVnmwkWpMKrbYmnFqE/2AXV51Q277PY2CqxKRatf3wBT8CxnFTdDZap8GtCFdP/" +
                "rfSMmesLAAA=",
            [60] =
                "H4sIAGxIOWsC/4WUS2/TQBDHx+4byqMFWt6Ed8uzlLakCFXk0UIQVaOmRQgO1SbeJAbHG62dtOmFIG7ckTghPgFckTjwOnGEG1+B" +
                "G1eEBLP2hsaxLTtabWZ+O/+dnR37OgA8UAEUcJ9hHH/xcYwm/H8U/I3iPIZjENz1CWjnKkzjPIujG4cawJM4Z3D04+jycQWWcb4v" +
                "tYWGkvDyPM5lyXrA+wjOcX4u8+v1cW9+fY6vGZpffwdX0XqB8ysZP9BRIBH/Buf3km9zfB998Z8l3x4RP9gRL84n8v8u+Y6O+Jb+" +
                "T8l3RujvCsnvj+S7I+KHQuKHFJcPR8TvCYkfk/F7I+L3BdRnFmPnFLd/RgL6Q/A7ko+G8IeS7xfOm00PryCoK25vHHC8MU9+oj+f" +
                "yPwPhvCnkh/ycQWeIXuJ4wrah0Utm97zv0X2TnHv5ohzB6/beJdn/6MhvLX/sRD+QfJYCP8k+XEfV536fJH1ORGR38mI/E6F6H+V" +
                "+qcj9M9E6J8N0f8m9cci9Mcj9M8F6Av+Q/LzDm/6vk+/JL8QwEV//pb9eVHwjv4UfEB+yy8F9O8Ispjqft8v+77vKowjm5B8wse7" +
                "II4sLrno0bbXD3m3k/+c6uY/6Xu/uh39lIy/6tPv8ehPOfm3816P/rRPv9e5P6Ev7m/G9371ee7vWghv3V884P0U9b0t6zvbUd8s" +
                "MxolZqaYYega5ZNpSBKLQjZr8xu3SIUu5R/Rgj0HlbUtC3TTRseCbtBMGnIZ056ZQjtL7DLaq2jH0Zw3Sd6gGhQNRsTyNDUt3W64" +
                "0tlyw9IL1iKxKdeJMZkWO7QsSOr2gk4NDX0Zs2DUNHqXNCi3oIYSJZNqMTcDXGeJnTba11TWnD9Ldco5HinLdcbFvpgw4wWao6b2" +
                "f6XjWaYFqte3wlPMtEnBTpGqXeNtbmIYeVJ4LB15xgyRn7XC9VKJcvy/alEt2ZgvFrFGbMuRYpUqw6NTuOeAySKipWLRojZsQANy" +
                "VcyPruiGbpaynFUpd7INdLsKU0XcnuN1wSasQ1WvMxuYoeX0TQomXXdmomH+eCxXYKXMqVXGNaBxsr7ItM4FuGGiZjNpyK7AbsBr" +
                "ZVhsC+qtQ4lrtiDBOWmAJXbSiE3cw6apQWomaSziXvAPRNwsqqIJAAA=",
            [21] =
                "H4sIAGxIOWsC/4VWSW8cRRR+PbZnTBICAcJqwBgwS1hMSAKBYOzxxuA4mXhsswQw5emamcI93VZ1jcnAxeIYCQkhTki55YSEuHGO" +
                "EEKIn4DEX+DAiVt41VUiXaluvbZKr+p9XW/5+htX7QLA4QrAOJjnDhw38ckWB/D/E+DfUbTHLR5o38F4Dq/ABNoJi1e0by6Pj8AU" +
                "2mkcozhGMp+Ln0A7k83NOy4ewGm0dRxHcIyB++j8Ov6q3VvNfAcOvoH2Mpheax4eQIh219Y/7vXv9qd5ghtQ2t8hr76RjL8Zu/+w" +
                "F3/UiX8k4y+Pjznx77Q85fE8f0c93PT3pY1/F9Hf3UR/x4j+7iH6u5fo7z6iv+MF/X2N9nu7/36vvgB+QPuT3fdACf6HxR/UzjkX" +
                "1/X9aeM/VLD/b7T/2P4eJvh9xMNdficK+L2Z4/fRAn41/6OBwR/z8DEn/+Me/1Un/6THb9Xh/wkPN/kP2fxTRP4nifxPEfmfLtH3" +
                "MZt/muD/GULfzxL6fo7Q9/OEvk8Q+n7hNnwEV9PoOGv7e7GgP62/VYu/VKCvfH0vF9Sfr2/G63/U0d8rBd83r7+THl518r/q8VNz" +
                "8p/y+Kk5/Jwu4G8zMPrTOc549VeBIZYE5vx4zcNrzvnxunc+1Jzz46yHV2GIsb8KDP5G5p109l9F7JvAxH+zBP/W4uc83MT/zsZ/" +
                "i4g/S8R/28ONfq7Z7zdH6Gee0E+d0M8CoZ9FQj9LhH6WCf2sFOhnyv7/0vvfKbhfaH6u2/oaBD/vEvysEvycJ/hZI/i5QPBzkeCn" +
                "WcDP1eAWP5dK+PnR1rdO8NMi+Nkg+Nkk+Nki+HmP4Od9gp8PCvj52fKj704fFvx+NX83LH+XM5+P/2Lxj0rwXy3+cQn+m8U/8XBz" +
                "Pv5u+dkmzsdPifORFZyPfwW3vs9Oyf3kX5u/TdwPQuJ+wIn7QafkflKpmPhdIn+PyC+I/J/dhq8xxaVgEdRZyiFVUsRd6G9fYH0O" +
                "81KyIYhYQSq+4NDuMQkhUwyaTSXPtXos5HIWXzYznCyLiDcWodWI1ZlTuG4y1cP1Pm+rRONbLBLhKh9+nsgwxXUj3nc8gzgV3ZiH" +
                "kzpnf/u86PZUn+0tR6ybwk6SROhcitkOZolTxeI2FrvFsPxY6XCLyQChlgh5uNLA9cIgVUl/ncdY3aUBH3DAYLbHDdZdw8UeExI6" +
                "QqbYI28ncQihSHWC0DTVZGnKU9iMhRo2ZbLHpRq2epzr8lpsn4fWKbguYINfWYr37etmYbjCuRpIPmve0VPYykg52dGB2izi0IkS" +
                "puAKDNFzsdNJsxwN09myxvRkIYkSmUJm1lfq8yChCzuo+v52fSCi0EZvKdbeTcFzrfMOlzxuc+jKZLCXfWWheD+b/AeCClnWcw8A" +
                "AA==",
            [142] =
                "H4sIAGxIOWsC/4VUyXITMRDt8UaAADEkEFaHnbAESEIIFAVZTMBVEFyYGweX7FFswYzGNSNTNicfuHDizI0f4AM4wZ0f4C/4BGjN" +
                "KNQIjUtyqdrqp379pB71fQAgDkAekjGJ8w+OeDGCf8PBXxntrMId6RtNpPAcVNBWFJ6TvrU0noeLaOdxFiDJ54COL6Bdiv8ne3Tc" +
                "gVW0jxR/0dCn5y9J5xqMzb8H9CHxbZVf3sGEgRfi+Ncqfm/sG2m4i/atit1n4A4ItAOlb79F/6SB6/oPZOj/oPTL+INGfCGu30eF" +
                "HzLwopZ/Kq5fGi9p+cuqTmk8Xb/DBl6AT2g/45zGecTQX4z5vyj+6TH4V4XPZOCyft9U/Y4aeEmr3zGjPiWtfrMZ9ZP6vyttxw3+" +
                "nKb/xBh8V//JDDyt/1RGfdP6Txv68pr+Mxn6f6L9peIrBn/yvn+r+s9Zvs+zxvehf5/njPrr7/u8gSfv23ES/guW/DIX/Bif/1LG" +
                "/ZVT7+NyxvtI818xzlfU+OcN/UXtfFczzjeFjhkn8V8z+pMT8y86Cf/1jPpI/InCb2Tgsr801P0tWO7vpqW/3LL0l9uW/rJo6S9L" +
                "lv6ybOkvdzL6S1n1F8m/Ysl/15J/1ZL/3n/4ehRRsdHnrkdhg0QUIhEy3gG/uU18CuthSIbAuICIvafQ7pIQXCIIvKNtEYS4rR5S" +
                "LyDuK9JChnpdhA9etN4g+BCxLebRWhUaNS5WluVeIrq49kkPF5sBF4RxGkKPsBB2WBiJRE6N7wQQ0XbAXegl9DXu0sHuoiGlELkT" +
                "aZ4jRxwFfR6xDqfunJTrN1/2uWA+3Qz8HhGsxTwmhuhOHTg+od+s0h5Fet5mNIJWEHjoq0UNEVLE3Uabcpq+Jb/5eNDzWJuJKl7E" +
                "MzIM+kKdbcsjnQj/xzFPSdRFwr+fau4IqQgAAA==",
        };

        private static readonly Dictionary<int, byte[]> Cache = new Dictionary<int, byte[]>();
        private static readonly Dictionary<int, TTNode315> RootCache = new Dictionary<int, TTNode315>();

        public static byte[] Get(int cid)
        {
            if (cid == 48) return ShaderTypeTree2022.Blob;
            byte[] b;
            if (Cache.TryGetValue(cid, out b)) return b;
            string s;
            if (!Encoded.TryGetValue(cid, out s)) return null;
            byte[] gz = Convert.FromBase64String(s);
            using (var ms = new MemoryStream(gz))
            using (var gs = new GZipStream(ms, CompressionMode.Decompress))
            using (var om = new MemoryStream())
            { gs.CopyTo(om); b = om.ToArray(); }
            Cache[cid] = b;
            return b;
        }

        public static TTNode315 Root(int cid)
        {
            if (cid == 48) return ShaderTypeTree2022.Root;
            TTNode315 r;
            if (RootCache.TryGetValue(cid, out r)) return r;
            byte[] b = Get(cid);
            if (b == null) return null;
            int p = 0;
            r = UnityFSTextureConverter.ParseTypeTree(b, ref p, b.Length);
            RootCache[cid] = r;
            return r;
        }
    }

    internal static class ShaderTreeUpgrade331
    {
        public static byte[] RemapObject(byte[] src, int baseOff, int alignBase, int expectSize,
                                         TTNode315 oldRoot, TTNode315 newRoot, int classId,
                                         List<int> cbBlobIndices)
        {
            if (oldRoot == null || newRoot == null) return null;
            var c = new UpgradeCtx330();
            int calc = ShaderTreeUpgrade330.ReadOld(oldRoot, src, baseOff, alignBase, 0, "", c);
            if (calc != expectSize) return null;
            if (classId == 48)
            {
                if (!ShaderTreeUpgrade330.BuildOverrides(c, cbBlobIndices)) return null;
            }
            else
            {
                ApplyClassOverrides(c, classId);
            }
            var b = new List<byte>(expectSize + 4096);
            ShaderTreeUpgrade330.WriteNode(newRoot, "", c, b);
            return b.ToArray();
        }

        private static void ApplyClassOverrides(UpgradeCtx330 c, int cid)
        {
            if (cid == 28) // Texture2D: m_IgnoreMasterTextureLimit -> m_IgnoreMipmapLimit
            {
                byte[] v;
                if (c.Raw.TryGetValue("/m_IgnoreMasterTextureLimit", out v) && v.Length >= 1)
                    c.Leaf["/m_IgnoreMipmapLimit"] = new byte[] { v[0] };
                c.Count["/m_MipmapLimitGroupName/Array"] = 0;
            }
            else if (cid == 21) // Material: m_ShaderKeywords(string) -> m_ValidKeywords(vector<string>)
            {
                byte[] v;
                var words = new List<string>();
                if (c.Raw.TryGetValue("/m_ShaderKeywords/Array", out v) && v.Length > 4)
                {
                    int n = UnityFSTextureConverter.ReadI32LE(v, 0);
                    if (n > 0 && n <= v.Length - 4)
                    {
                        string kw = Encoding.UTF8.GetString(v, 4, n);
                        foreach (string w in kw.Split(new char[] { ' ', '\t', '\r', '\n' },
                                                      StringSplitOptions.RemoveEmptyEntries))
                            words.Add(w);
                    }
                }
                const string vb = "/m_ValidKeywords/Array";
                c.Count[vb] = words.Count;
                for (int i = 0; i < words.Count; i++)
                    c.Leaf[vb + "[" + i + "]"] = ShaderTreeUpgrade330.Str(words[i]);
                c.Count["/m_InvalidKeywords/Array"] = 0;
                c.Count["/m_SavedProperties/m_Ints/Array"] = 0;
            }
        }
    }
}
