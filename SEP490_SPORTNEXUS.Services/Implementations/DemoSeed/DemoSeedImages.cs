using System;

namespace SEP490_SPORTNEXUS_BE.Services.Implementations.DemoSeed
{
    /// <summary>
    /// Ảnh của dữ liệu mẫu: ảnh miễn phí bản quyền từ Unsplash (đã xem từng ảnh, đúng môn / đúng nội dung), đã tải lên Cloudinary của dự án
    /// qua POST /api/v1/uploads/images. Avatar / logo đội đã cắt vuông 512px theo khuôn mặt.
    /// </summary>
    internal static class DemoSeedImages
    {
        public static readonly string[] BadmintonCourt =
        {
            "https://res.cloudinary.com/mvd6zp8c/image/upload/v1795530055/sportnexus/general/ff922991-85f6-4b0b-8cad-9c88c883a439/zbduhpjese8hegwee9zu.jpg",
            "https://res.cloudinary.com/mvd6zp8c/image/upload/v1795530058/sportnexus/general/ff922991-85f6-4b0b-8cad-9c88c883a439/maoxqzinwrqexldtdsxf.jpg",
            "https://res.cloudinary.com/mvd6zp8c/image/upload/v1795530061/sportnexus/general/ff922991-85f6-4b0b-8cad-9c88c883a439/ywitzkiia5lhzxy6ax98.jpg",
            "https://res.cloudinary.com/mvd6zp8c/image/upload/v1795530066/sportnexus/general/ff922991-85f6-4b0b-8cad-9c88c883a439/a2m0msdopkzyxvbzmebt.jpg",
            "https://res.cloudinary.com/mvd6zp8c/image/upload/v1795530070/sportnexus/general/ff922991-85f6-4b0b-8cad-9c88c883a439/xzakplhau52ieteqajsz.jpg",
            "https://res.cloudinary.com/mvd6zp8c/image/upload/v1795530075/sportnexus/general/ff922991-85f6-4b0b-8cad-9c88c883a439/agqmc5u5066mrkuuaegm.jpg",
            "https://res.cloudinary.com/mvd6zp8c/image/upload/v1795530079/sportnexus/general/ff922991-85f6-4b0b-8cad-9c88c883a439/fas1dsljr2jfe8htykln.jpg",
            "https://res.cloudinary.com/mvd6zp8c/image/upload/v1795530083/sportnexus/general/ff922991-85f6-4b0b-8cad-9c88c883a439/idvoj9fgafic51zu9diw.jpg",
            "https://res.cloudinary.com/mvd6zp8c/image/upload/v1795530087/sportnexus/general/ff922991-85f6-4b0b-8cad-9c88c883a439/fqin6n5v1l5y9rncykgm.jpg",
        };
        public static readonly string[] BadmintonAction =
        {
            "https://res.cloudinary.com/mvd6zp8c/image/upload/v1795530090/sportnexus/general/ff922991-85f6-4b0b-8cad-9c88c883a439/bjtpx9omjq4sak5mhv88.jpg",
            "https://res.cloudinary.com/mvd6zp8c/image/upload/v1795530094/sportnexus/general/ff922991-85f6-4b0b-8cad-9c88c883a439/yycqoyaa4hkugebf1sba.jpg",
            "https://res.cloudinary.com/mvd6zp8c/image/upload/v1795530097/sportnexus/general/ff922991-85f6-4b0b-8cad-9c88c883a439/ar2wvgfj8hpqebglqntp.jpg",
            "https://res.cloudinary.com/mvd6zp8c/image/upload/v1795530102/sportnexus/general/ff922991-85f6-4b0b-8cad-9c88c883a439/mm2qhzb2xx1xvymiow7u.jpg",
        };
        public static readonly string[] PickleballCourt =
        {
            "https://res.cloudinary.com/mvd6zp8c/image/upload/v1795530105/sportnexus/general/ff922991-85f6-4b0b-8cad-9c88c883a439/qqjjinpeh9uidsmtpwsl.jpg",
            "https://res.cloudinary.com/mvd6zp8c/image/upload/v1795530110/sportnexus/general/ff922991-85f6-4b0b-8cad-9c88c883a439/a0tzlsbjdscsznnh3lyn.jpg",
            "https://res.cloudinary.com/mvd6zp8c/image/upload/v1795530114/sportnexus/general/ff922991-85f6-4b0b-8cad-9c88c883a439/l8aa20p5wq5v7xjaldza.jpg",
            "https://res.cloudinary.com/mvd6zp8c/image/upload/v1795530118/sportnexus/general/ff922991-85f6-4b0b-8cad-9c88c883a439/ttplvztxtqgyw2dn20kz.jpg",
            "https://res.cloudinary.com/mvd6zp8c/image/upload/v1795530122/sportnexus/general/ff922991-85f6-4b0b-8cad-9c88c883a439/dwwdjsuet3s45p7duobo.jpg",
            "https://res.cloudinary.com/mvd6zp8c/image/upload/v1795530126/sportnexus/general/ff922991-85f6-4b0b-8cad-9c88c883a439/phzdf2bvmye6g0hx2ysd.jpg",
        };
        public static readonly string[] PickleballGear =
        {
            "https://res.cloudinary.com/mvd6zp8c/image/upload/v1795530130/sportnexus/general/ff922991-85f6-4b0b-8cad-9c88c883a439/yp9cpeqclvuophk6sfrb.jpg",
            "https://res.cloudinary.com/mvd6zp8c/image/upload/v1795530134/sportnexus/general/ff922991-85f6-4b0b-8cad-9c88c883a439/mnhfvhhz2ckhgdhgf3ym.jpg",
            "https://res.cloudinary.com/mvd6zp8c/image/upload/v1795530139/sportnexus/general/ff922991-85f6-4b0b-8cad-9c88c883a439/i3sdhijaln8n8ku5seik.jpg",
            "https://res.cloudinary.com/mvd6zp8c/image/upload/v1795530143/sportnexus/general/ff922991-85f6-4b0b-8cad-9c88c883a439/ee4cykl5ix1iq1ezkicc.jpg",
        };
        public static readonly string[] FootballField =
        {
            "https://res.cloudinary.com/mvd6zp8c/image/upload/v1795530147/sportnexus/general/ff922991-85f6-4b0b-8cad-9c88c883a439/hgurxzt12ncgqxkapnri.jpg",
            "https://res.cloudinary.com/mvd6zp8c/image/upload/v1795530150/sportnexus/general/ff922991-85f6-4b0b-8cad-9c88c883a439/owi3phs6jqc5oexcozvk.jpg",
            "https://res.cloudinary.com/mvd6zp8c/image/upload/v1795530154/sportnexus/general/ff922991-85f6-4b0b-8cad-9c88c883a439/t7f1qry2fi4ouql4s2et.jpg",
            "https://res.cloudinary.com/mvd6zp8c/image/upload/v1795530158/sportnexus/general/ff922991-85f6-4b0b-8cad-9c88c883a439/clidoxfnthrjdsznyjtn.jpg",
            "https://res.cloudinary.com/mvd6zp8c/image/upload/v1795530162/sportnexus/general/ff922991-85f6-4b0b-8cad-9c88c883a439/fczyj8bg3mkyr6cjn0d5.jpg",
            "https://res.cloudinary.com/mvd6zp8c/image/upload/v1795530166/sportnexus/general/ff922991-85f6-4b0b-8cad-9c88c883a439/r1kenzeypxii0bczvavg.jpg",
            "https://res.cloudinary.com/mvd6zp8c/image/upload/v1795530170/sportnexus/general/ff922991-85f6-4b0b-8cad-9c88c883a439/cg1aeeqow5uzuwcewjzr.jpg",
            "https://res.cloudinary.com/mvd6zp8c/image/upload/v1795530174/sportnexus/general/ff922991-85f6-4b0b-8cad-9c88c883a439/fmvbvojyeuv1tr4tyksj.jpg",
            "https://res.cloudinary.com/mvd6zp8c/image/upload/v1795530178/sportnexus/general/ff922991-85f6-4b0b-8cad-9c88c883a439/kdw2d4d2q8vcafoheake.jpg",
            "https://res.cloudinary.com/mvd6zp8c/image/upload/v1795530182/sportnexus/general/ff922991-85f6-4b0b-8cad-9c88c883a439/tvze653opcim2pk9cmwu.jpg",
            "https://res.cloudinary.com/mvd6zp8c/image/upload/v1795530185/sportnexus/general/ff922991-85f6-4b0b-8cad-9c88c883a439/k7kmbsohabdd8bd5wwib.jpg",
        };
        public static readonly string[] FootballAction =
        {
            "https://res.cloudinary.com/mvd6zp8c/image/upload/v1795530188/sportnexus/general/ff922991-85f6-4b0b-8cad-9c88c883a439/pqnlpc7hg67pr3zmjecu.jpg",
            "https://res.cloudinary.com/mvd6zp8c/image/upload/v1795530193/sportnexus/general/ff922991-85f6-4b0b-8cad-9c88c883a439/zwxxfdmpiofceivmfss8.jpg",
            "https://res.cloudinary.com/mvd6zp8c/image/upload/v1795530197/sportnexus/general/ff922991-85f6-4b0b-8cad-9c88c883a439/taqrusvkndupjduzslrn.jpg",
            "https://res.cloudinary.com/mvd6zp8c/image/upload/v1795530201/sportnexus/general/ff922991-85f6-4b0b-8cad-9c88c883a439/vlmrjaiw7x4ge5qyvyhi.jpg",
            "https://res.cloudinary.com/mvd6zp8c/image/upload/v1795530204/sportnexus/general/ff922991-85f6-4b0b-8cad-9c88c883a439/og9vslbli4t4brsw0mqa.jpg",
        };
        public static readonly string[] TennisCourt =
        {
            "https://res.cloudinary.com/mvd6zp8c/image/upload/v1795530209/sportnexus/general/ff922991-85f6-4b0b-8cad-9c88c883a439/qagz2amtaykcchkxsmyn.jpg",
            "https://res.cloudinary.com/mvd6zp8c/image/upload/v1795530212/sportnexus/general/ff922991-85f6-4b0b-8cad-9c88c883a439/sv1rix3pppkzgripf1cu.jpg",
            "https://res.cloudinary.com/mvd6zp8c/image/upload/v1795530216/sportnexus/general/ff922991-85f6-4b0b-8cad-9c88c883a439/ranczmrrzl7yh2lxhjkg.jpg",
            "https://res.cloudinary.com/mvd6zp8c/image/upload/v1795530221/sportnexus/general/ff922991-85f6-4b0b-8cad-9c88c883a439/jnasiexrrz7wfosgektg.jpg",
            "https://res.cloudinary.com/mvd6zp8c/image/upload/v1795530226/sportnexus/general/ff922991-85f6-4b0b-8cad-9c88c883a439/y3vm6c6dapq6e5a6rpig.jpg",
            "https://res.cloudinary.com/mvd6zp8c/image/upload/v1795530230/sportnexus/general/ff922991-85f6-4b0b-8cad-9c88c883a439/kymsrrsjeclrujvxz9cx.jpg",
            "https://res.cloudinary.com/mvd6zp8c/image/upload/v1795530233/sportnexus/general/ff922991-85f6-4b0b-8cad-9c88c883a439/ajzdx0roklxle6bbgv8s.jpg",
            "https://res.cloudinary.com/mvd6zp8c/image/upload/v1795530236/sportnexus/general/ff922991-85f6-4b0b-8cad-9c88c883a439/c2k1cc9fgrxwrxgudjos.jpg",
        };
        public static readonly string[] TennisAction =
        {
            "https://res.cloudinary.com/mvd6zp8c/image/upload/v1795530240/sportnexus/general/ff922991-85f6-4b0b-8cad-9c88c883a439/o42lngrlb5txqszrvsxz.jpg",
            "https://res.cloudinary.com/mvd6zp8c/image/upload/v1795530243/sportnexus/general/ff922991-85f6-4b0b-8cad-9c88c883a439/ddgrsyrav3kga4rg6d7k.jpg",
            "https://res.cloudinary.com/mvd6zp8c/image/upload/v1795530248/sportnexus/general/ff922991-85f6-4b0b-8cad-9c88c883a439/qw37s80i9fu8wiet5zyt.jpg",
            "https://res.cloudinary.com/mvd6zp8c/image/upload/v1795530251/sportnexus/general/ff922991-85f6-4b0b-8cad-9c88c883a439/xbxqohsmcshdqyl19ulb.jpg",
        };
        public static readonly string[] BasketballCourt =
        {
            "https://res.cloudinary.com/mvd6zp8c/image/upload/v1795530256/sportnexus/general/ff922991-85f6-4b0b-8cad-9c88c883a439/chbtpkjgdcbgx3wkcdn6.jpg",
            "https://res.cloudinary.com/mvd6zp8c/image/upload/v1795530260/sportnexus/general/ff922991-85f6-4b0b-8cad-9c88c883a439/vkg0jrgfuno2qx2fvxfz.jpg",
            "https://res.cloudinary.com/mvd6zp8c/image/upload/v1795530264/sportnexus/general/ff922991-85f6-4b0b-8cad-9c88c883a439/ixbu82tagfjepukjrv12.jpg",
            "https://res.cloudinary.com/mvd6zp8c/image/upload/v1795530270/sportnexus/general/ff922991-85f6-4b0b-8cad-9c88c883a439/fp49lbturoabe5fszmx3.jpg",
            "https://res.cloudinary.com/mvd6zp8c/image/upload/v1795530274/sportnexus/general/ff922991-85f6-4b0b-8cad-9c88c883a439/lz5wxfqfz0txph5rqqdp.jpg",
            "https://res.cloudinary.com/mvd6zp8c/image/upload/v1795530278/sportnexus/general/ff922991-85f6-4b0b-8cad-9c88c883a439/w0yiv4elrfeurn5bakp0.jpg",
        };
        public static readonly string[] BasketballAction =
        {
            "https://res.cloudinary.com/mvd6zp8c/image/upload/v1795530281/sportnexus/general/ff922991-85f6-4b0b-8cad-9c88c883a439/zblq7jo4cjiviee02ylu.jpg",
            "https://res.cloudinary.com/mvd6zp8c/image/upload/v1795530285/sportnexus/general/ff922991-85f6-4b0b-8cad-9c88c883a439/deikqxfagu136vantxpr.jpg",
        };
        public static readonly string[] VolleyballCourt =
        {
            "https://res.cloudinary.com/mvd6zp8c/image/upload/v1795530289/sportnexus/general/ff922991-85f6-4b0b-8cad-9c88c883a439/dw5lgoqxselxuebizoww.jpg",
            "https://res.cloudinary.com/mvd6zp8c/image/upload/v1795530293/sportnexus/general/ff922991-85f6-4b0b-8cad-9c88c883a439/sgngkbdqpgugmdhkch7u.jpg",
            "https://res.cloudinary.com/mvd6zp8c/image/upload/v1795530296/sportnexus/general/ff922991-85f6-4b0b-8cad-9c88c883a439/e5bvu2hvhaa5xbgx1wdv.jpg",
            "https://res.cloudinary.com/mvd6zp8c/image/upload/v1795530300/sportnexus/general/ff922991-85f6-4b0b-8cad-9c88c883a439/qe6ismxisb19l513o0p2.jpg",
            "https://res.cloudinary.com/mvd6zp8c/image/upload/v1795530305/sportnexus/general/ff922991-85f6-4b0b-8cad-9c88c883a439/dhj5tiuhv2mdxwovpvg3.jpg",
            "https://res.cloudinary.com/mvd6zp8c/image/upload/v1795530309/sportnexus/general/ff922991-85f6-4b0b-8cad-9c88c883a439/mhjfq2hndayq3qh3wpsw.jpg",
            "https://res.cloudinary.com/mvd6zp8c/image/upload/v1795530313/sportnexus/general/ff922991-85f6-4b0b-8cad-9c88c883a439/bti6tubnmjf6o2ee0dns.jpg",
            "https://res.cloudinary.com/mvd6zp8c/image/upload/v1795530316/sportnexus/general/ff922991-85f6-4b0b-8cad-9c88c883a439/ewc0nhe9mhgl8aizpwqc.jpg",
        };
        public static readonly string[] AvatarMale =
        {
            "https://res.cloudinary.com/mvd6zp8c/image/upload/v1795530319/sportnexus/general/ff922991-85f6-4b0b-8cad-9c88c883a439/ximada2nxou6jckvqcql.jpg",
            "https://res.cloudinary.com/mvd6zp8c/image/upload/v1795530322/sportnexus/general/ff922991-85f6-4b0b-8cad-9c88c883a439/wggudg2b08e1mocfb9dt.jpg",
            "https://res.cloudinary.com/mvd6zp8c/image/upload/v1795530324/sportnexus/general/ff922991-85f6-4b0b-8cad-9c88c883a439/df6ozvt3xgmsfvtqvorl.jpg",
            "https://res.cloudinary.com/mvd6zp8c/image/upload/v1795530326/sportnexus/general/ff922991-85f6-4b0b-8cad-9c88c883a439/kkwpqri8gibk1trmsqmx.jpg",
            "https://res.cloudinary.com/mvd6zp8c/image/upload/v1795530329/sportnexus/general/ff922991-85f6-4b0b-8cad-9c88c883a439/ulj4eawbyffg7fgqbm4x.jpg",
            "https://res.cloudinary.com/mvd6zp8c/image/upload/v1795530332/sportnexus/general/ff922991-85f6-4b0b-8cad-9c88c883a439/sk7nldzz2wiw85vbkjdx.jpg",
            "https://res.cloudinary.com/mvd6zp8c/image/upload/v1795530335/sportnexus/general/ff922991-85f6-4b0b-8cad-9c88c883a439/pjdsmndkwrfoiobn3m95.jpg",
            "https://res.cloudinary.com/mvd6zp8c/image/upload/v1795530338/sportnexus/general/ff922991-85f6-4b0b-8cad-9c88c883a439/n9rlurta9pzqn2g7f9ry.jpg",
            "https://res.cloudinary.com/mvd6zp8c/image/upload/v1795530341/sportnexus/general/ff922991-85f6-4b0b-8cad-9c88c883a439/nkj1ujpdqbvrpmfq4uyi.jpg",
            "https://res.cloudinary.com/mvd6zp8c/image/upload/v1795530344/sportnexus/general/ff922991-85f6-4b0b-8cad-9c88c883a439/icjlnwyblj5mxuwpiltk.jpg",
            "https://res.cloudinary.com/mvd6zp8c/image/upload/v1795530347/sportnexus/general/ff922991-85f6-4b0b-8cad-9c88c883a439/tgw7pxodmkfecxpi8iqe.jpg",
            "https://res.cloudinary.com/mvd6zp8c/image/upload/v1795530354/sportnexus/general/ff922991-85f6-4b0b-8cad-9c88c883a439/dfqi4hrjjzah60k8lcts.jpg",
            "https://res.cloudinary.com/mvd6zp8c/image/upload/v1795530359/sportnexus/general/ff922991-85f6-4b0b-8cad-9c88c883a439/l8qbbt8n693xhuc1vols.jpg",
            "https://res.cloudinary.com/mvd6zp8c/image/upload/v1795530364/sportnexus/general/ff922991-85f6-4b0b-8cad-9c88c883a439/q3iyvrywdqnujm4jxxwe.jpg",
        };
        public static readonly string[] AvatarFemale =
        {
            "https://res.cloudinary.com/mvd6zp8c/image/upload/v1795530367/sportnexus/general/ff922991-85f6-4b0b-8cad-9c88c883a439/icao4why2fxpunco8dsh.jpg",
            "https://res.cloudinary.com/mvd6zp8c/image/upload/v1795530370/sportnexus/general/ff922991-85f6-4b0b-8cad-9c88c883a439/og71cclgwdxkpnd0epxq.jpg",
            "https://res.cloudinary.com/mvd6zp8c/image/upload/v1795530372/sportnexus/general/ff922991-85f6-4b0b-8cad-9c88c883a439/yuck5unqsvr22unlwinf.jpg",
            "https://res.cloudinary.com/mvd6zp8c/image/upload/v1795530375/sportnexus/general/ff922991-85f6-4b0b-8cad-9c88c883a439/g0iinzhy8phouhknlevy.jpg",
            "https://res.cloudinary.com/mvd6zp8c/image/upload/v1795530378/sportnexus/general/ff922991-85f6-4b0b-8cad-9c88c883a439/wyyk2gmffe5dtwfcow1l.jpg",
            "https://res.cloudinary.com/mvd6zp8c/image/upload/v1795530380/sportnexus/general/ff922991-85f6-4b0b-8cad-9c88c883a439/ujmg2eqwhuryahrclj1v.jpg",
            "https://res.cloudinary.com/mvd6zp8c/image/upload/v1795530384/sportnexus/general/ff922991-85f6-4b0b-8cad-9c88c883a439/puhqezny6ds0chjrlgm0.jpg",
            "https://res.cloudinary.com/mvd6zp8c/image/upload/v1795530386/sportnexus/general/ff922991-85f6-4b0b-8cad-9c88c883a439/el8r65lhawnzkgeudmbw.jpg",
            "https://res.cloudinary.com/mvd6zp8c/image/upload/v1795530389/sportnexus/general/ff922991-85f6-4b0b-8cad-9c88c883a439/kjqp8d2sxirm7reckb0k.jpg",
            "https://res.cloudinary.com/mvd6zp8c/image/upload/v1795530392/sportnexus/general/ff922991-85f6-4b0b-8cad-9c88c883a439/m1k7lbe7jhviubnxjhys.jpg",
            "https://res.cloudinary.com/mvd6zp8c/image/upload/v1795530394/sportnexus/general/ff922991-85f6-4b0b-8cad-9c88c883a439/owlulj5p0yinmtltrvpc.jpg",
        };
        public static readonly string[] Team =
        {
            "https://res.cloudinary.com/mvd6zp8c/image/upload/v1795530399/sportnexus/general/ff922991-85f6-4b0b-8cad-9c88c883a439/msdsnvwdpflywr7rhv2t.jpg",
            "https://res.cloudinary.com/mvd6zp8c/image/upload/v1795530402/sportnexus/general/ff922991-85f6-4b0b-8cad-9c88c883a439/sddueikuu0uonfdrfy0m.jpg",
            "https://res.cloudinary.com/mvd6zp8c/image/upload/v1795530406/sportnexus/general/ff922991-85f6-4b0b-8cad-9c88c883a439/uakndykagolkzsvxbzvd.jpg",
            "https://res.cloudinary.com/mvd6zp8c/image/upload/v1795530408/sportnexus/general/ff922991-85f6-4b0b-8cad-9c88c883a439/ay8f7gvincb9j34w07ey.jpg",
            "https://res.cloudinary.com/mvd6zp8c/image/upload/v1795530412/sportnexus/general/ff922991-85f6-4b0b-8cad-9c88c883a439/tp08nv7sry4nenlxsp8f.jpg",
        };
        public static readonly string[] Trophy =
        {
            "https://res.cloudinary.com/mvd6zp8c/image/upload/v1795530415/sportnexus/general/ff922991-85f6-4b0b-8cad-9c88c883a439/fhoevpokggy2dpu0h3z8.jpg",
            "https://res.cloudinary.com/mvd6zp8c/image/upload/v1795530419/sportnexus/general/ff922991-85f6-4b0b-8cad-9c88c883a439/supkzmcuysehosh6kc2i.jpg",
            "https://res.cloudinary.com/mvd6zp8c/image/upload/v1795530422/sportnexus/general/ff922991-85f6-4b0b-8cad-9c88c883a439/ah6k5jhh282dw0vxocnr.jpg",
        };
        public static readonly string[] ProductShuttle =
        {
            "https://res.cloudinary.com/mvd6zp8c/image/upload/v1795530425/sportnexus/general/ff922991-85f6-4b0b-8cad-9c88c883a439/iau6udwiaeb2vl9pzld2.jpg",
            "https://res.cloudinary.com/mvd6zp8c/image/upload/v1795530429/sportnexus/general/ff922991-85f6-4b0b-8cad-9c88c883a439/wluoy9lhnanl9vonwhga.jpg",
            "https://res.cloudinary.com/mvd6zp8c/image/upload/v1795530433/sportnexus/general/ff922991-85f6-4b0b-8cad-9c88c883a439/odkf3eqecoaisipi9ypy.jpg",
        };
        public static readonly string[] ProductWater =
        {
            "https://res.cloudinary.com/mvd6zp8c/image/upload/v1795530436/sportnexus/general/ff922991-85f6-4b0b-8cad-9c88c883a439/eustloogsophfoug7nl7.jpg",
            "https://res.cloudinary.com/mvd6zp8c/image/upload/v1795530439/sportnexus/general/ff922991-85f6-4b0b-8cad-9c88c883a439/tsniyrx6sd1ltimp6yjb.jpg",
            "https://res.cloudinary.com/mvd6zp8c/image/upload/v1795530443/sportnexus/general/ff922991-85f6-4b0b-8cad-9c88c883a439/izxzzlmecbxvlatbi2h9.jpg",
        };
        public static readonly string[] ProductBall =
        {
            "https://res.cloudinary.com/mvd6zp8c/image/upload/v1795530448/sportnexus/general/ff922991-85f6-4b0b-8cad-9c88c883a439/kfo2qns8sxgdjjnpipvy.jpg",
            "https://res.cloudinary.com/mvd6zp8c/image/upload/v1795530460/sportnexus/general/ff922991-85f6-4b0b-8cad-9c88c883a439/tcdr9dco3kbjwrb4qaht.jpg",
            "https://res.cloudinary.com/mvd6zp8c/image/upload/v1795530465/sportnexus/general/ff922991-85f6-4b0b-8cad-9c88c883a439/uecygjkreyv4qc6wrve1.jpg",
        };
        public static readonly string[] ProductTennis =
        {
            "https://res.cloudinary.com/mvd6zp8c/image/upload/v1795530469/sportnexus/general/ff922991-85f6-4b0b-8cad-9c88c883a439/z8rjwuqupxtu9oowgsnp.jpg",
        };

        /// <summary>Ảnh cơ sở theo môn: ảnh sân trước, ảnh thi đấu sau</summary>
        public static string[] FacilityPool(string sport) => sport switch
        {
            DemoSeedContent.Badminton => Concat(BadmintonCourt, BadmintonAction),
            DemoSeedContent.Pickleball => Concat(PickleballCourt, PickleballGear),
            DemoSeedContent.Football => Concat(FootballField, FootballAction),
            DemoSeedContent.Tennis => Concat(TennisCourt, TennisAction),
            DemoSeedContent.Basketball => Concat(BasketballCourt, BasketballAction),
            _ => VolleyballCourt
        };

        /// <summary>Ảnh thi đấu / dụng cụ theo môn (bài viết cộng đồng, ảnh bìa giải)</summary>
        public static string[] ActionPool(string sport) => sport switch
        {
            DemoSeedContent.Badminton => BadmintonAction,
            DemoSeedContent.Pickleball => Concat(PickleballGear, new[] { PickleballCourt[0] }),
            DemoSeedContent.Football => FootballAction,
            DemoSeedContent.Tennis => TennisAction,
            DemoSeedContent.Basketball => BasketballAction,
            _ => VolleyballCourt
        };

        private static string[] Concat(string[] a, string[] b)
        {
            var r = new string[a.Length + b.Length];
            a.CopyTo(r, 0);
            b.CopyTo(r, a.Length);
            return r;
        }
    }
}
