using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace SistemInformasiNilaiAkademik.Models
{
    [Table("kehadiran")]
    public class Kehadiran : ISoftDeletable
    {
        [Key]
        [Column("id_kehadiran")]
        public int IdKehadiran { get; set; }

        [Required]
        [Column("id_siswa")]
        public int IdSiswa { get; set; }

        [Required]
        [Column("id_mapel")]
        public int IdMapel { get; set; }

        [Required]
        [Column("id_periode")]
        public int IdPeriode { get; set; }

        [Required]
        [Column("id_guru")]
        public int IdGuru { get; set; }

        [Required]
        [Column("tanggal")]
        public DateTime Tanggal { get; set; } = DateTime.Today;

        [Required]
        [StringLength(50)]
        [Column("pertemuan")]
        public string Pertemuan { get; set; } = "Pertemuan 1";

        [Required]
        [StringLength(20)]
        [Column("status_kehadiran")]
        public string StatusKehadiran { get; set; } = "Hadir"; // Hadir, Izin, Sakit, Alpa

        [StringLength(255)]
        [Column("keterangan")]
        public string? Keterangan { get; set; }

        [Column("diinput_pada")]
        public DateTime DiinputPada { get; set; } = DateTime.UtcNow;

        [Column("diubah_pada")]
        public DateTime? DiubahPada { get; set; }

        [Column("is_deleted")]
        public bool IsDeleted { get; set; }

        [Column("deleted_at")]
        public DateTime? DeletedAt { get; set; }

        [Column("deleted_by")]
        public int? DeletedBy { get; set; }

        [ForeignKey("IdSiswa")]
        public virtual Siswa? Siswa { get; set; }

        [ForeignKey("IdMapel")]
        public virtual Mapel? Mapel { get; set; }

        [ForeignKey("IdPeriode")]
        public virtual PeriodeAkademik? Periode { get; set; }

        [ForeignKey("IdGuru")]
        public virtual Guru? Guru { get; set; }
    }
}
