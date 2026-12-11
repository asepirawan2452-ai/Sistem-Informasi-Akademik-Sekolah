namespace SistemInformasiNilaiAkademik.ViewModels
{
    public class DaftarHadirViewModel
    {
        public int IdKelas { get; set; }
        public int IdMapel { get; set; }
        public int IdPeriode { get; set; }
        public string Pertemuan { get; set; } = "Pertemuan 1";
        public DateTime Tanggal { get; set; } = DateTime.Today;
        public bool ShowDeleted { get; set; }

        public string NamaKelas { get; set; } = "-";
        public string NamaMapel { get; set; } = "-";
        public string NamaPeriode { get; set; } = "-";

        public decimal BobotKehadiran { get; set; }
        public decimal BobotHarian { get; set; } = 30m;
        public decimal BobotUTS { get; set; } = 30m;
        public decimal BobotUAS { get; set; } = 40m;

        public List<PertemuanInfoItem> DaftarPertemuanAda { get; set; } = new();
        public List<PertemuanInfoItem> DaftarPertemuanTerhapus { get; set; } = new();
        public List<SiswaKehadiranItem> SiswaKehadiranList { get; set; } = new();
        public List<RingkasanKehadiranSiswa> RingkasanKehadiran { get; set; } = new();
    }

    public class PertemuanInfoItem
    {
        public string Pertemuan { get; set; } = string.Empty;
        public DateTime Tanggal { get; set; }
    }

    public class SiswaKehadiranItem
    {
        public int IdSiswa { get; set; }
        public string Nis { get; set; } = string.Empty;
        public string NamaSiswa { get; set; } = string.Empty;
        public int? IdKehadiran { get; set; }
        public string StatusKehadiran { get; set; } = "Hadir";
        public string? Keterangan { get; set; }
    }

    public class RingkasanKehadiranSiswa
    {
        public int IdSiswa { get; set; }
        public string Nis { get; set; } = string.Empty;
        public string NamaSiswa { get; set; } = string.Empty;
        public int Hadir { get; set; }
        public int Izin { get; set; }
        public int Sakit { get; set; }
        public int Alpa { get; set; }
        public int TotalPertemuan { get; set; }
        public decimal SkorKehadiran { get; set; }
    }
}
