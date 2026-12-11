using Microsoft.EntityFrameworkCore;
using SistemInformasiNilaiAkademik.Models;

namespace SistemInformasiNilaiAkademik.Data
{
    public class AppDbContext : DbContext
    {
        public AppDbContext(DbContextOptions<AppDbContext> options) : base(options)
        {
        }

        public DbSet<Role> Roles => Set<Role>();
        public DbSet<Pengguna> Pengguna => Set<Pengguna>();
        public DbSet<Jurusan> Jurusan => Set<Jurusan>();
        public DbSet<Guru> Guru => Set<Guru>();
        public DbSet<Kelas> Kelas => Set<Kelas>();
        public DbSet<Siswa> Siswa => Set<Siswa>();
        public DbSet<PeriodeAkademik> PeriodeAkademik => Set<PeriodeAkademik>();
        public DbSet<Mapel> Mapel => Set<Mapel>();
        public DbSet<KomponenNilai> KomponenNilai => Set<KomponenNilai>();
        public DbSet<BobotNilai> BobotNilai => Set<BobotNilai>();
        public DbSet<PenugasanMengajar> PenugasanMengajar => Set<PenugasanMengajar>();
        public DbSet<Nilai> Nilai => Set<Nilai>();
        public DbSet<Kehadiran> Kehadiran => Set<Kehadiran>();
        public DbSet<LogPerubahanNilai> LogPerubahanNilai => Set<LogPerubahanNilai>();
        public DbSet<RekapNilai> RekapNilai => Set<RekapNilai>();
        public DbSet<RentangNilaiHuruf> RentangNilaiHuruf => Set<RentangNilaiHuruf>();

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);

            // Indexes & Unique Constraints
            modelBuilder.Entity<Role>()
                .HasIndex(r => r.NamaRole)
                .IsUnique();

            modelBuilder.Entity<Pengguna>()
                .HasIndex(p => p.Username)
                .IsUnique();

            modelBuilder.Entity<Jurusan>()
                .HasIndex(j => j.Kode)
                .IsUnique();

            modelBuilder.Entity<Guru>()
                .HasIndex(g => g.NipNrg)
                .IsUnique();

            modelBuilder.Entity<Guru>()
                .HasIndex(g => g.IdPengguna)
                .IsUnique();

            modelBuilder.Entity<Kelas>()
                .HasIndex(k => k.NamaKelas)
                .IsUnique();

            modelBuilder.Entity<Kelas>()
                .HasIndex(k => k.IdWaliKelas)
                .IsUnique()
                .HasFilter(null); // allow nulls

            modelBuilder.Entity<Siswa>()
                .HasIndex(s => s.Nis)
                .IsUnique();

            modelBuilder.Entity<Siswa>()
                .HasIndex(s => s.Nisn)
                .IsUnique();

            modelBuilder.Entity<Mapel>()
                .HasIndex(m => m.KodeMapel)
                .IsUnique();

            modelBuilder.Entity<KomponenNilai>()
                .HasIndex(k => k.NamaKomponen)
                .IsUnique();

            // Nilai unique composite (mendukung banyak tugas harian: Tugas 1, Tugas 2, Tugas 3, dst.)
            modelBuilder.Entity<Nilai>()
                .HasIndex(n => new { n.IdSiswa, n.IdMapel, n.IdPeriode, n.IdKomponen, n.NamaTugas })
                .IsUnique();

            // Bobot Nilai unique composite
            modelBuilder.Entity<BobotNilai>()
                .HasIndex(b => new { b.IdMapel, b.IdKomponen })
                .IsUnique();

            // Rekap Nilai unique composite
            modelBuilder.Entity<RekapNilai>()
                .HasIndex(r => new { r.IdSiswa, r.IdMapel, r.IdPeriode })
                .IsUnique();

            // Penugasan Mengajar unique composite
            modelBuilder.Entity<PenugasanMengajar>()
                .HasIndex(p => new { p.IdGuru, p.IdMapel, p.IdKelas, p.IdPeriode })
                .IsUnique();

            // Kehadiran unique composite (per siswa, mapel, periode, pertemuan)
            modelBuilder.Entity<Kehadiran>()
                .HasIndex(k => new { k.IdSiswa, k.IdMapel, k.IdPeriode, k.Pertemuan })
                .IsUnique();

            // Delete Behaviors (Protect data integrity as per SRS)
            modelBuilder.Entity<Siswa>()
                .HasOne(s => s.Kelas)
                .WithMany(k => k.SiswaList)
                .HasForeignKey(s => s.IdKelas)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<Nilai>()
                .HasOne(n => n.Siswa)
                .WithMany(s => s.NilaiList)
                .HasForeignKey(n => n.IdSiswa)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<Nilai>()
                .HasOne(n => n.Mapel)
                .WithMany(m => m.NilaiList)
                .HasForeignKey(n => n.IdMapel)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<Nilai>()
                .HasOne(n => n.GuruPenginput)
                .WithMany(g => g.NilaiDiinputList)
                .HasForeignKey(n => n.IdGuruPenginput)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<RekapNilai>()
                .HasOne(r => r.Siswa)
                .WithMany(s => s.RekapNilaiList)
                .HasForeignKey(r => r.IdSiswa)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<Kelas>()
                .HasOne(k => k.WaliKelas)
                .WithOne(g => g.KelasWali)
                .HasForeignKey<Kelas>(k => k.IdWaliKelas)
                .OnDelete(DeleteBehavior.SetNull);

            modelBuilder.Entity<PenugasanMengajar>()
                .HasOne(p => p.Guru)
                .WithMany(g => g.PenugasanList)
                .HasForeignKey(p => p.IdGuru)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<PenugasanMengajar>()
                .HasOne(p => p.Kelas)
                .WithMany(k => k.PenugasanList)
                .HasForeignKey(p => p.IdKelas)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<PenugasanMengajar>()
                .HasOne(p => p.Mapel)
                .WithMany(m => m.PenugasanList)
                .HasForeignKey(p => p.IdMapel)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<LogPerubahanNilai>()
                .HasOne(l => l.Nilai)
                .WithMany(n => n.LogPerubahanList)
                .HasForeignKey(l => l.IdNilai)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<Kehadiran>()
                .HasOne(k => k.Siswa)
                .WithMany(s => s.KehadiranList)
                .HasForeignKey(k => k.IdSiswa)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<Kehadiran>()
                .HasOne(k => k.Mapel)
                .WithMany(m => m.KehadiranList)
                .HasForeignKey(k => k.IdMapel)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<Kehadiran>()
                .HasOne(k => k.Guru)
                .WithMany(g => g.KehadiranList)
                .HasForeignKey(k => k.IdGuru)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<Kehadiran>()
                .HasOne(k => k.Periode)
                .WithMany(p => p.KehadiranList)
                .HasForeignKey(k => k.IdPeriode)
                .OnDelete(DeleteBehavior.Cascade);

            // Global Query Filters untuk Soft Delete di database
            modelBuilder.Entity<Pengguna>().HasQueryFilter(e => !e.IsDeleted);
            modelBuilder.Entity<Guru>().HasQueryFilter(e => !e.IsDeleted);
            modelBuilder.Entity<Kelas>().HasQueryFilter(e => !e.IsDeleted);
            modelBuilder.Entity<Siswa>().HasQueryFilter(e => !e.IsDeleted);
            modelBuilder.Entity<PeriodeAkademik>().HasQueryFilter(e => !e.IsDeleted);
            modelBuilder.Entity<Mapel>().HasQueryFilter(e => !e.IsDeleted);
            modelBuilder.Entity<BobotNilai>().HasQueryFilter(e => !e.IsDeleted);
            modelBuilder.Entity<PenugasanMengajar>().HasQueryFilter(e => !e.IsDeleted);
            modelBuilder.Entity<Nilai>().HasQueryFilter(e => !e.IsDeleted);
            modelBuilder.Entity<Kehadiran>().HasQueryFilter(e => !e.IsDeleted);
            modelBuilder.Entity<RekapNilai>().HasQueryFilter(e => !e.IsDeleted);
            modelBuilder.Entity<LogPerubahanNilai>().HasQueryFilter(l => !l.Nilai!.IsDeleted);
        }

        private readonly HashSet<object> _hardDeleteEntities = new();

        public void SoftDelete(ISoftDeletable entity, int? deletedBy = null)
        {
            entity.IsDeleted = true;
            entity.DeletedAt = DateTime.UtcNow;
            entity.DeletedBy = deletedBy;
        }

        public void RestoreSoftDeleted(ISoftDeletable entity)
        {
            entity.IsDeleted = false;
            entity.DeletedAt = null;
            entity.DeletedBy = null;
        }

        public void HardDelete<T>(T entity) where T : class
        {
            _hardDeleteEntities.Add(entity);
            Set<T>().Remove(entity);
        }

        public void HardDeleteRange<T>(IEnumerable<T> entities) where T : class
        {
            foreach (var entity in entities)
            {
                _hardDeleteEntities.Add(entity);
                Set<T>().Remove(entity);
            }
        }

        public override int SaveChanges(bool acceptAllChangesOnSuccess)
        {
            ConvertDeletesToSoftDeletes();
            try
            {
                return base.SaveChanges(acceptAllChangesOnSuccess);
            }
            finally
            {
                _hardDeleteEntities.Clear();
            }
        }

        public override async Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
        {
            ConvertDeletesToSoftDeletes();
            try
            {
                return await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
            }
            finally
            {
                _hardDeleteEntities.Clear();
            }
        }

        private void ConvertDeletesToSoftDeletes()
        {
            foreach (var entry in ChangeTracker.Entries<ISoftDeletable>())
            {
                if (entry.State == EntityState.Deleted && !_hardDeleteEntities.Contains(entry.Entity))
                {
                    entry.State = EntityState.Modified;
                    entry.Entity.IsDeleted = true;
                    entry.Entity.DeletedAt ??= DateTime.UtcNow;
                }
            }
        }
    }
}
