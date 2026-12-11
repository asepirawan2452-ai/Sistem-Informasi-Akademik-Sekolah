using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using SistemInformasiNilaiAkademik.Data;
using SistemInformasiNilaiAkademik.Models;
using SistemInformasiNilaiAkademik.Services;
using SistemInformasiNilaiAkademik.ViewModels;

namespace SistemInformasiNilaiAkademik.Controllers
{
    [Authorize(Roles = "Admin")]
    public class AdminController : Controller
    {
        private readonly AppDbContext _context;
        private readonly INilaiService _nilaiService;

        public AdminController(AppDbContext context, INilaiService nilaiService)
        {
            _context = context;
            _nilaiService = nilaiService;
        }

        private async Task<PeriodeAkademikAdminViewModel> BuildPeriodeAkademikViewModelAsync(PeriodeAkademikFormViewModel? form = null, bool showDeleted = false)
        {
            var daftarPeriode = await (showDeleted
                    ? _context.PeriodeAkademik.IgnoreQueryFilters().Where(p => p.IsDeleted)
                    : _context.PeriodeAkademik.AsQueryable())
                .OrderByDescending(p => p.TahunAjaran)
                .ThenByDescending(p => p.Semester == "Genap")
                .ToListAsync();
            var periodeAktif = await _context.PeriodeAkademik.FirstOrDefaultAsync(p => p.Status == "Aktif");
            var tahunAjaranBerikutnya = periodeAktif?.TahunAjaran ?? string.Empty;
            var bagianTahun = tahunAjaranBerikutnya.Split('/', StringSplitOptions.TrimEntries);
            if (periodeAktif?.Semester == "Genap" && bagianTahun.Length == 2 &&
                int.TryParse(bagianTahun[0], out var tahunMulai) && int.TryParse(bagianTahun[1], out var tahunSelesai))
            {
                tahunAjaranBerikutnya = $"{tahunMulai + 1}/{tahunSelesai + 1}";
            }

            ViewBag.ShowDeleted = showDeleted;

            return new PeriodeAkademikAdminViewModel
            {
                Form = form ?? new PeriodeAkademikFormViewModel
                {
                    TahunAjaran = tahunAjaranBerikutnya,
                    Semester = periodeAktif?.Semester == "Ganjil" ? "Genap" : "Ganjil"
                },
                DaftarPeriode = daftarPeriode,
                PeriodeAktif = periodeAktif
            };
        }

        // ==================== PERIODE AKADEMIK ====================
        public async Task<IActionResult> PeriodeAkademik(bool showDeleted = false)
        {
            return View(await BuildPeriodeAkademikViewModelAsync(showDeleted: showDeleted));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> TambahPeriodeAkademik(PeriodeAkademikAdminViewModel model)
        {
            model.Form ??= new PeriodeAkademikFormViewModel();
            var form = model.Form;
            var tahunParts = string.IsNullOrWhiteSpace(form.TahunAjaran)
                ? Array.Empty<string>()
                : form.TahunAjaran.Split('/', StringSplitOptions.TrimEntries);
            if (tahunParts.Length != 2 ||
                !int.TryParse(tahunParts[0], out var tahunMulai) ||
                !int.TryParse(tahunParts[1], out var tahunSelesai) ||
                tahunSelesai != tahunMulai + 1)
            {
                ModelState.AddModelError("Form.TahunAjaran", "Tahun ajaran harus berurutan, misalnya 2025/2026.");
            }

            if (form.TanggalMulai == default)
            {
                ModelState.AddModelError("Form.TanggalMulai", "Tanggal mulai wajib diisi.");
            }

            if (form.TanggalSelesai == default)
            {
                ModelState.AddModelError("Form.TanggalSelesai", "Tanggal selesai wajib diisi.");
            }
            else if (form.TanggalSelesai.Date < form.TanggalMulai.Date)
            {
                ModelState.AddModelError("Form.TanggalSelesai", "Tanggal selesai harus sama atau setelah tanggal mulai.");
            }

            var existingPeriode = await _context.PeriodeAkademik
                .IgnoreQueryFilters()
                .FirstOrDefaultAsync(p => p.TahunAjaran == form.TahunAjaran && p.Semester == form.Semester);
            if (existingPeriode != null)
            {
                ModelState.AddModelError("Form.Semester", existingPeriode.IsDeleted
                    ? "Periode tersebut sudah ada di data terhapus. Pulihkan dari daftar data terhapus."
                    : "Periode untuk semester dan tahun ajaran tersebut sudah tersedia.");
            }

            if (!ModelState.IsValid)
            {
                return View("PeriodeAkademik", await BuildPeriodeAkademikViewModelAsync(form));
            }

            var periodeAktif = await _context.PeriodeAkademik.FirstOrDefaultAsync(p => p.Status == "Aktif");
            var periodeBaru = new PeriodeAkademik
            {
                NamaPeriode = $"Semester {form.Semester} {form.TahunAjaran}",
                Semester = form.Semester,
                TahunAjaran = form.TahunAjaran,
                TanggalMulai = form.TanggalMulai.Date,
                TanggalSelesai = form.TanggalSelesai.Date,
                Status = periodeAktif == null ? "Aktif" : "Nonaktif"
            };

            if (form.SalinPenugasanPeriodeAktif && periodeAktif != null)
            {
                var penugasanAktif = await _context.PenugasanMengajar
                    .Where(p => p.IdPeriode == periodeAktif.IdPeriode)
                    .ToListAsync();

                foreach (var penugasan in penugasanAktif)
                {
                    periodeBaru.PenugasanList.Add(new PenugasanMengajar
                    {
                        IdGuru = penugasan.IdGuru,
                        IdMapel = penugasan.IdMapel,
                        IdKelas = penugasan.IdKelas,
                        Periode = periodeBaru
                    });
                }
            }

            _context.PeriodeAkademik.Add(periodeBaru);
            await _context.SaveChangesAsync();

            var jumlahPenugasan = periodeBaru.PenugasanList.Count;
            TempData["SuccessMessage"] = periodeAktif == null
                ? $"{periodeBaru.NamaPeriode} dibuat dan langsung diaktifkan."
                : jumlahPenugasan > 0
                    ? $"{periodeBaru.NamaPeriode} dibuat dengan menyalin {jumlahPenugasan} penugasan. Aktifkan periode tersebut saat mulai digunakan."
                    : $"{periodeBaru.NamaPeriode} berhasil dibuat. Aktifkan periode tersebut saat mulai digunakan.";

            return RedirectToAction(nameof(PeriodeAkademik));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> AktifkanPeriodeAkademik(int id)
        {
            var periodeDipilih = await _context.PeriodeAkademik.FindAsync(id);
            if (periodeDipilih == null)
            {
                return NotFound();
            }

            var semuaPeriode = await _context.PeriodeAkademik.ToListAsync();
            foreach (var periode in semuaPeriode)
            {
                periode.Status = periode.IdPeriode == id ? "Aktif" : "Nonaktif";
            }

            await _context.SaveChangesAsync();
            TempData["SuccessMessage"] = $"Periode aktif sekarang {periodeDipilih.NamaPeriode}. Input nilai, rekap, dan rapor mengikuti periode ini.";
            return RedirectToAction(nameof(PeriodeAkademik));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeletePeriodeAkademik(int id)
        {
            var periode = await _context.PeriodeAkademik.FindAsync(id);
            if (periode == null) return NotFound();

            if (periode.Status == "Aktif")
            {
                TempData["ErrorMessage"] = $"Periode aktif ({periode.NamaPeriode}) tidak dapat dihapus. Aktifkan periode lain terlebih dahulu.";
                return RedirectToAction(nameof(PeriodeAkademik));
            }

            periode.Status = "Nonaktif";
            _context.SoftDelete(periode, GetCurrentUserId());
            await _context.SaveChangesAsync();

            TempData["SuccessMessage"] = $"Periode {periode.NamaPeriode} berhasil dihapus (soft delete).";
            return RedirectToAction(nameof(PeriodeAkademik));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RestorePeriodeAkademik(int id)
        {
            var periode = await _context.PeriodeAkademik.IgnoreQueryFilters().FirstOrDefaultAsync(p => p.IdPeriode == id);
            if (periode == null) return NotFound();

            _context.RestoreSoftDeleted(periode);
            await _context.SaveChangesAsync();

            TempData["SuccessMessage"] = $"Periode {periode.NamaPeriode} berhasil dipulihkan.";
            return RedirectToAction(nameof(PeriodeAkademik), new { showDeleted = true });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> HardDeletePeriodeAkademik(int id)
        {
            var periode = await _context.PeriodeAkademik.IgnoreQueryFilters()
                .Include(p => p.PenugasanList)
                .Include(p => p.NilaiList)
                .Include(p => p.RekapNilaiList)
                .Include(p => p.KehadiranList)
                .FirstOrDefaultAsync(p => p.IdPeriode == id);
            if (periode == null) return NotFound();

            if (!periode.IsDeleted || periode.Status == "Aktif")
            {
                TempData["ErrorMessage"] = "Hanya periode nonaktif yang sudah berada di arsip terhapus yang dapat dihapus permanen.";
                return RedirectToAction(nameof(PeriodeAkademik), new { showDeleted = true });
            }

            _context.HardDeleteRange(periode.KehadiranList);
            _context.HardDeleteRange(periode.RekapNilaiList);
            _context.HardDeleteRange(periode.NilaiList);
            _context.HardDeleteRange(periode.PenugasanList);
            _context.HardDelete(periode);
            await _context.SaveChangesAsync();

            TempData["SuccessMessage"] = $"Periode {periode.NamaPeriode} berhasil dihapus permanen dari database.";
            return RedirectToAction(nameof(PeriodeAkademik), new { showDeleted = true });
        }

        // ==================== DASHBOARD ADMIN ====================
        public async Task<IActionResult> Index()
        {
            var periodeAktif = await _context.PeriodeAkademik.FirstOrDefaultAsync(p => p.Status == "Aktif");
            var totalSiswa = await _context.Siswa.CountAsync();
            var totalGuru = await _context.Guru.CountAsync();
            var totalKelas = await _context.Kelas.CountAsync();
            var totalMapel = await _context.Mapel.CountAsync();
            var totalPengguna = await _context.Pengguna.CountAsync();
            var totalNilai = periodeAktif == null
                ? 0
                : await _context.Nilai.CountAsync(n => n.IdPeriode == periodeAktif.IdPeriode);

            var siswaTerbaru = await _context.Siswa
                .Include(s => s.Kelas)
                .OrderByDescending(s => s.IdSiswa)
                .Take(5)
                .ToListAsync();

            var logTerbaru = await _context.LogPerubahanNilai
                .Include(l => l.Pengguna)
                .Include(l => l.Nilai)
                    .ThenInclude(n => n!.Mapel)
                .Include(l => l.Nilai)
                    .ThenInclude(n => n!.Siswa)
                .Where(l => periodeAktif != null && l.Nilai != null && l.Nilai.IdPeriode == periodeAktif.IdPeriode)
                .OrderByDescending(l => l.WaktuPerubahan)
                .Take(5)
                .ToListAsync();

            var distJurusan = await _context.Kelas
                .Include(k => k.Jurusan)
                .GroupBy(k => k.Jurusan != null ? k.Jurusan.Kode : "Lainnya")
                .Select(g => new { Jurusan = g.Key, Count = g.Count() })
                .ToDictionaryAsync(x => x.Jurusan, x => x.Count);

            var model = new AdminDashboardViewModel
            {
                TotalSiswa = totalSiswa,
                TotalGuru = totalGuru,
                TotalKelas = totalKelas,
                TotalMapel = totalMapel,
                TotalPengguna = totalPengguna,
                TotalNilaiTercatat = totalNilai,
                NamaPeriodeAktif = periodeAktif?.NamaPeriode ?? "Belum ada periode aktif",
                SiswaTerbaru = siswaTerbaru,
                LogTerbaru = logTerbaru,
                DistribusiJurusan = distJurusan
            };

            return View(model);
        }

        // ==================== FR-02: MASTER DATA SISWA ====================
        public async Task<IActionResult> Siswa(string? search, int? kelasId, bool showDeleted = false)
        {
            var query = (showDeleted
                    ? _context.Siswa.IgnoreQueryFilters().Where(s => s.IsDeleted)
                    : _context.Siswa.AsQueryable())
                .Include(s => s.Kelas)
                .AsQueryable();

            if (!string.IsNullOrWhiteSpace(search))
            {
                var q = search.Trim().ToLower();
                query = query.Where(s => s.NamaSiswa.ToLower().Contains(q) || s.Nis.Contains(q) || s.Nisn.Contains(q));
            }

            if (kelasId.HasValue && kelasId.Value > 0)
            {
                query = query.Where(s => s.IdKelas == kelasId.Value);
            }

            ViewBag.KelasList = new SelectList(await _context.Kelas.OrderBy(k => k.NamaKelas).ToListAsync(), "IdKelas", "NamaKelas", kelasId);
            ViewBag.Search = search;
            ViewBag.ShowDeleted = showDeleted;

            var list = await query.OrderBy(s => s.NamaSiswa).ToListAsync();
            return View(list);
        }

        [HttpGet]
        public async Task<IActionResult> CreateSiswa()
        {
            var model = new SiswaFormViewModel
            {
                KelasList = new SelectList(await _context.Kelas.OrderBy(k => k.NamaKelas).ToListAsync(), "IdKelas", "NamaKelas")
            };
            return View(model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CreateSiswa(SiswaFormViewModel model)
        {
            var existingNis = await _context.Siswa.IgnoreQueryFilters().FirstOrDefaultAsync(s => s.Nis == model.Nis);
            if (existingNis != null)
            {
                ModelState.AddModelError("Nis", existingNis.IsDeleted
                    ? "NIS sudah terdaftar pada data terhapus. Pulihkan data siswa lama jika ingin menggunakannya kembali."
                    : "NIS sudah terdaftar.");
            }
            var existingNisn = await _context.Siswa.IgnoreQueryFilters().FirstOrDefaultAsync(s => s.Nisn == model.Nisn);
            if (existingNisn != null)
            {
                ModelState.AddModelError("Nisn", existingNisn.IsDeleted
                    ? "NISN sudah terdaftar pada data terhapus. Pulihkan data siswa lama jika ingin menggunakannya kembali."
                    : "NISN sudah terdaftar.");
            }

            if (!ModelState.IsValid)
            {
                model.KelasList = new SelectList(await _context.Kelas.OrderBy(k => k.NamaKelas).ToListAsync(), "IdKelas", "NamaKelas", model.IdKelas);
                return View(model);
            }

            var siswa = new Siswa
            {
                Nis = model.Nis,
                Nisn = model.Nisn,
                NamaSiswa = model.NamaSiswa,
                JenisKelamin = model.JenisKelamin,
                TanggalLahir = model.TanggalLahir,
                Alamat = model.Alamat ?? string.Empty,
                IdKelas = model.IdKelas,
                Status = model.Status
            };

            _context.Siswa.Add(siswa);
            await _context.SaveChangesAsync();

            TempData["SuccessMessage"] = $"Siswa {siswa.NamaSiswa} berhasil ditambahkan.";
            return RedirectToAction(nameof(Siswa));
        }

        [HttpGet]
        public async Task<IActionResult> EditSiswa(int id)
        {
            var s = await _context.Siswa.FindAsync(id);
            if (s == null) return NotFound();

            var model = new SiswaFormViewModel
            {
                IdSiswa = s.IdSiswa,
                Nis = s.Nis,
                Nisn = s.Nisn,
                NamaSiswa = s.NamaSiswa,
                JenisKelamin = s.JenisKelamin,
                TanggalLahir = s.TanggalLahir,
                Alamat = s.Alamat,
                IdKelas = s.IdKelas,
                Status = s.Status,
                KelasList = new SelectList(await _context.Kelas.OrderBy(k => k.NamaKelas).ToListAsync(), "IdKelas", "NamaKelas", s.IdKelas)
            };
            return View(model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> EditSiswa(int id, SiswaFormViewModel model)
        {
            if (id != model.IdSiswa) return NotFound();

            if (await _context.Siswa.IgnoreQueryFilters().AnyAsync(s => s.Nis == model.Nis && s.IdSiswa != id))
            {
                ModelState.AddModelError("Nis", "NIS sudah digunakan oleh siswa lain.");
            }
            if (await _context.Siswa.IgnoreQueryFilters().AnyAsync(s => s.Nisn == model.Nisn && s.IdSiswa != id))
            {
                ModelState.AddModelError("Nisn", "NISN sudah digunakan oleh siswa lain.");
            }

            if (!ModelState.IsValid)
            {
                model.KelasList = new SelectList(await _context.Kelas.OrderBy(k => k.NamaKelas).ToListAsync(), "IdKelas", "NamaKelas", model.IdKelas);
                return View(model);
            }

            var s = await _context.Siswa.FindAsync(id);
            if (s == null) return NotFound();

            s.Nis = model.Nis;
            s.Nisn = model.Nisn;
            s.NamaSiswa = model.NamaSiswa;
            s.JenisKelamin = model.JenisKelamin;
            s.TanggalLahir = model.TanggalLahir;
            s.Alamat = model.Alamat ?? string.Empty;
            s.IdKelas = model.IdKelas;
            s.Status = model.Status;

            _context.Siswa.Update(s);
            await _context.SaveChangesAsync();

            TempData["SuccessMessage"] = $"Data siswa {s.NamaSiswa} berhasil diperbarui.";
            return RedirectToAction(nameof(Siswa));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteSiswa(int id)
        {
            var s = await _context.Siswa.FirstOrDefaultAsync(x => x.IdSiswa == id);
            if (s == null) return NotFound();

            s.Status = "Nonaktif";
            _context.SoftDelete(s, GetCurrentUserId());
            await _context.SaveChangesAsync();

            TempData["SuccessMessage"] = $"Siswa {s.NamaSiswa} berhasil dihapus (soft delete).";
            return RedirectToAction(nameof(Siswa));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RestoreSiswa(int id)
        {
            var s = await _context.Siswa.IgnoreQueryFilters().FirstOrDefaultAsync(x => x.IdSiswa == id);
            if (s == null) return NotFound();

            _context.RestoreSoftDeleted(s);
            s.Status = "Aktif";
            await _context.SaveChangesAsync();

            TempData["SuccessMessage"] = $"Data siswa {s.NamaSiswa} berhasil dipulihkan.";
            return RedirectToAction(nameof(Siswa), new { showDeleted = true });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> HardDeleteSiswa(int id)
        {
            var s = await _context.Siswa.IgnoreQueryFilters()
                .Include(x => x.NilaiList)
                .Include(x => x.RekapNilaiList)
                .Include(x => x.KehadiranList)
                .FirstOrDefaultAsync(x => x.IdSiswa == id);
            if (s == null) return NotFound();

            if (!s.IsDeleted)
            {
                TempData["ErrorMessage"] = "Hapus data siswa terlebih dahulu (soft delete) sebelum menghapus permanen.";
                return RedirectToAction(nameof(Siswa));
            }

            _context.HardDeleteRange(s.KehadiranList);
            _context.HardDeleteRange(s.RekapNilaiList);
            _context.HardDeleteRange(s.NilaiList);
            _context.HardDelete(s);
            await _context.SaveChangesAsync();

            TempData["SuccessMessage"] = $"Data siswa {s.NamaSiswa} berhasil dihapus permanen dari database.";
            return RedirectToAction(nameof(Siswa), new { showDeleted = true });
        }

        // ==================== FR-03: MASTER DATA GURU ====================
        public async Task<IActionResult> Guru(string? search, bool showDeleted = false)
        {
            var query = (showDeleted
                    ? _context.Guru.IgnoreQueryFilters().Where(g => g.IsDeleted)
                    : _context.Guru.AsQueryable())
                .Include(g => g.Pengguna)
                .Include(g => g.KelasWali)
                .Include(g => g.PenugasanList)
                    .ThenInclude(p => p.Mapel)
                .AsQueryable();

            if (!string.IsNullOrWhiteSpace(search))
            {
                var q = search.Trim().ToLower();
                query = query.Where(g => g.Nama.ToLower().Contains(q) || g.NipNrg.Contains(q));
            }

            var list = await query.OrderBy(g => g.Nama).ToListAsync();
            ViewBag.Search = search;
            ViewBag.ShowDeleted = showDeleted;
            return View(list);
        }

        [HttpGet]
        public async Task<IActionResult> CreateGuru()
        {
            // Ambil akun pengguna dengan role Guru atau WaliKelas yang belum ditautkan ke data Guru
            var existingGuruUserIds = await _context.Guru.IgnoreQueryFilters().Select(g => g.IdPengguna).ToListAsync();
            var unlinkedUsers = await _context.Pengguna
                .Include(p => p.Role)
                .Where(p => !existingGuruUserIds.Contains(p.IdPengguna) && p.Role != null && (p.Role.NamaRole == "Guru" || p.Role.NamaRole == "WaliKelas"))
                .ToListAsync();

            var model = new GuruFormViewModel
            {
                PenggunaList = new SelectList(unlinkedUsers, "IdPengguna", "Nama")
            };
            return View(model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CreateGuru(GuruFormViewModel model)
        {
            var existingNip = await _context.Guru.IgnoreQueryFilters().FirstOrDefaultAsync(g => g.NipNrg == model.NipNrg);
            if (existingNip != null)
            {
                ModelState.AddModelError("NipNrg", existingNip.IsDeleted
                    ? "NIP/NRG sudah terdaftar pada data guru terhapus. Pulihkan data guru lama jika ingin menggunakannya kembali."
                    : "NIP/NRG sudah terdaftar.");
            }

            // Jika admin mengisi username & password baru untuk membuat akun pengguna sekaligus
            if (model.IdPengguna == 0 && !string.IsNullOrWhiteSpace(model.Username) && !string.IsNullOrWhiteSpace(model.Password))
            {
                if (await _context.Pengguna.IgnoreQueryFilters().AnyAsync(p => p.Username.ToLower() == model.Username.Trim().ToLower()))
                {
                    ModelState.AddModelError("Username", "Username sudah digunakan.");
                }
            }

            if (!ModelState.IsValid)
            {
                var existingGuruUserIds = await _context.Guru.IgnoreQueryFilters().Select(g => g.IdPengguna).ToListAsync();
                var unlinkedUsers = await _context.Pengguna
                    .Include(p => p.Role)
                    .Where(p => !existingGuruUserIds.Contains(p.IdPengguna) && p.Role != null && (p.Role.NamaRole == "Guru" || p.Role.NamaRole == "WaliKelas"))
                    .ToListAsync();
                model.PenggunaList = new SelectList(unlinkedUsers, "IdPengguna", "Nama", model.IdPengguna);
                return View(model);
            }

            int idPenggunaFinal = model.IdPengguna;
            if (idPenggunaFinal == 0)
            {
                var roleGuru = await _context.Roles.FirstAsync(r => r.NamaRole == "Guru");
                var newPengguna = new Pengguna
                {
                    Nama = model.Nama,
                    Username = model.Username.Trim(),
                    PasswordHash = BCrypt.Net.BCrypt.HashPassword(model.Password!),
                    IdRole = roleGuru.IdRole,
                    Status = "Aktif"
                };
                _context.Pengguna.Add(newPengguna);
                await _context.SaveChangesAsync();
                idPenggunaFinal = newPengguna.IdPengguna;
            }

            var guru = new Guru
            {
                IdPengguna = idPenggunaFinal,
                NipNrg = model.NipNrg,
                Nama = model.Nama,
                Status = model.Status
            };

            _context.Guru.Add(guru);
            await _context.SaveChangesAsync();

            TempData["SuccessMessage"] = $"Guru {guru.Nama} berhasil ditambahkan.";
            return RedirectToAction(nameof(Guru));
        }

        [HttpGet]
        public async Task<IActionResult> EditGuru(int id)
        {
            var g = await _context.Guru.Include(x => x.Pengguna).FirstOrDefaultAsync(x => x.IdGuru == id);
            if (g == null) return NotFound();

            var model = new GuruFormViewModel
            {
                IdGuru = g.IdGuru,
                IdPengguna = g.IdPengguna,
                NipNrg = g.NipNrg,
                Nama = g.Nama,
                Status = g.Status,
                Username = g.Pengguna?.Username ?? string.Empty
            };
            return View(model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> EditGuru(int id, GuruFormViewModel model)
        {
            if (id != model.IdGuru) return NotFound();

            if (await _context.Guru.IgnoreQueryFilters().AnyAsync(g => g.NipNrg == model.NipNrg && g.IdGuru != id))
            {
                ModelState.AddModelError("NipNrg", "NIP/NRG sudah digunakan guru lain.");
            }

            if (!ModelState.IsValid)
            {
                return View(model);
            }

            var g = await _context.Guru.Include(x => x.Pengguna).FirstOrDefaultAsync(x => x.IdGuru == id);
            if (g == null) return NotFound();

            g.NipNrg = model.NipNrg;
            g.Nama = model.Nama;
            g.Status = model.Status;

            if (g.Pengguna != null)
            {
                g.Pengguna.Nama = model.Nama;
                if (!string.IsNullOrWhiteSpace(model.Password))
                {
                    g.Pengguna.PasswordHash = BCrypt.Net.BCrypt.HashPassword(model.Password);
                }
            }

            _context.Guru.Update(g);
            await _context.SaveChangesAsync();

            TempData["SuccessMessage"] = $"Data guru {g.Nama} berhasil diperbarui.";
            return RedirectToAction(nameof(Guru));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteGuru(int id)
        {
            var g = await _context.Guru
                .Include(x => x.Pengguna)
                .Include(x => x.PenugasanList)
                .Include(x => x.KelasWali)
                .FirstOrDefaultAsync(x => x.IdGuru == id);

            if (g == null) return NotFound();

            int userId = GetCurrentUserId();

            if (g.KelasWali != null)
            {
                g.KelasWali.IdWaliKelas = null;
            }

            foreach (var p in g.PenugasanList)
            {
                _context.SoftDelete(p, userId);
            }

            if (g.Pengguna != null)
            {
                g.Pengguna.Status = "Nonaktif";
            }

            g.Status = "Nonaktif";
            _context.SoftDelete(g, userId);
            await _context.SaveChangesAsync();

            TempData["SuccessMessage"] = $"Guru {g.Nama} berhasil dihapus (soft delete).";
            return RedirectToAction(nameof(Guru));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RestoreGuru(int id)
        {
            var g = await _context.Guru.IgnoreQueryFilters()
                .Include(x => x.Pengguna)
                .FirstOrDefaultAsync(x => x.IdGuru == id);
            if (g == null) return NotFound();

            _context.RestoreSoftDeleted(g);
            g.Status = "Aktif";
            if (g.Pengguna != null && !g.Pengguna.IsDeleted)
            {
                g.Pengguna.Status = "Aktif";
            }

            await _context.SaveChangesAsync();
            TempData["SuccessMessage"] = $"Data guru {g.Nama} berhasil dipulihkan.";
            return RedirectToAction(nameof(Guru), new { showDeleted = true });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> HardDeleteGuru(int id)
        {
            var g = await _context.Guru.IgnoreQueryFilters()
                .Include(x => x.PenugasanList)
                .Include(x => x.NilaiDiinputList)
                .Include(x => x.KehadiranList)
                .Include(x => x.KelasWali)
                .FirstOrDefaultAsync(x => x.IdGuru == id);
            if (g == null) return NotFound();

            if (!g.IsDeleted)
            {
                TempData["ErrorMessage"] = "Hapus data guru terlebih dahulu (soft delete) sebelum menghapus permanen.";
                return RedirectToAction(nameof(Guru));
            }

            if (g.NilaiDiinputList.Any() || g.KehadiranList.Any())
            {
                TempData["ErrorMessage"] = $"Guru {g.Nama} tidak dapat dihapus permanen karena masih tercatat sebagai penginput pada riwayat nilai atau kehadiran siswa.";
                return RedirectToAction(nameof(Guru), new { showDeleted = true });
            }

            if (g.KelasWali != null)
            {
                g.KelasWali.IdWaliKelas = null;
            }

            _context.HardDeleteRange(g.PenugasanList);
            _context.HardDelete(g);
            await _context.SaveChangesAsync();

            TempData["SuccessMessage"] = $"Data guru {g.Nama} berhasil dihapus permanen dari database.";
            return RedirectToAction(nameof(Guru), new { showDeleted = true });
        }

        // ==================== FR-04: MASTER DATA MAPEL ====================
        public async Task<IActionResult> Mapel(string? search, string? kelompok, bool showDeleted = false)
        {
            var query = (showDeleted
                    ? _context.Mapel.IgnoreQueryFilters().Where(m => m.IsDeleted)
                    : _context.Mapel.AsQueryable())
                .Include(m => m.Jurusan)
                .AsQueryable();

            if (!string.IsNullOrWhiteSpace(search))
            {
                var q = search.Trim().ToLower();
                query = query.Where(m => m.NamaMapel.ToLower().Contains(q) || m.KodeMapel.ToLower().Contains(q));
            }

            if (!string.IsNullOrWhiteSpace(kelompok))
            {
                query = query.Where(m => m.Kelompok == kelompok);
            }

            ViewBag.Search = search;
            ViewBag.Kelompok = kelompok;
            ViewBag.ShowDeleted = showDeleted;

            var list = await query.OrderBy(m => m.KodeMapel).ToListAsync();
            return View(list);
        }

        [HttpGet]
        public async Task<IActionResult> CreateMapel()
        {
            var model = new MapelFormViewModel
            {
                JurusanList = new SelectList(await _context.Jurusan.OrderBy(j => j.Nama).ToListAsync(), "IdJurusan", "Nama")
            };
            return View(model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CreateMapel(MapelFormViewModel model)
        {
            var normalizedKode = model.KodeMapel.Trim().ToUpper();
            var existingKode = await _context.Mapel.IgnoreQueryFilters().FirstOrDefaultAsync(m => m.KodeMapel.ToUpper() == normalizedKode);
            if (existingKode != null)
            {
                ModelState.AddModelError("KodeMapel", existingKode.IsDeleted
                    ? "Kode mata pelajaran sudah ada di data terhapus. Pulihkan data lama jika ingin menggunakannya kembali."
                    : "Kode mata pelajaran sudah digunakan.");
            }

            if (!ModelState.IsValid)
            {
                model.JurusanList = new SelectList(await _context.Jurusan.OrderBy(j => j.Nama).ToListAsync(), "IdJurusan", "Nama", model.IdJurusan);
                return View(model);
            }

            var mapel = new Mapel
            {
                KodeMapel = normalizedKode,
                NamaMapel = model.NamaMapel.Trim(),
                Kelompok = model.Kelompok,
                IdJurusan = model.Kelompok == "Kejuruan" ? model.IdJurusan : null,
                Deskripsi = model.Deskripsi,
                Status = model.Status
            };

            _context.Mapel.Add(mapel);
            await _context.SaveChangesAsync();

            // Beri bobot default 0% Kehadiran, 30% Harian, 30% UTS, 40% UAS otomatis
            var kompKehadiran = await _context.KomponenNilai.FirstOrDefaultAsync(k => k.NamaKomponen == "Kehadiran");
            var kompHarian = await _context.KomponenNilai.FirstOrDefaultAsync(k => k.NamaKomponen == "Harian");
            var kompUTS = await _context.KomponenNilai.FirstOrDefaultAsync(k => k.NamaKomponen == "UTS");
            var kompUAS = await _context.KomponenNilai.FirstOrDefaultAsync(k => k.NamaKomponen == "UAS");

            if (kompHarian != null && kompUTS != null && kompUAS != null)
            {
                if (kompKehadiran != null)
                {
                    _context.BobotNilai.Add(new BobotNilai { IdMapel = mapel.IdMapel, IdKomponen = kompKehadiran.IdKomponen, Persentase = 0m });
                }
                _context.BobotNilai.AddRange(
                    new BobotNilai { IdMapel = mapel.IdMapel, IdKomponen = kompHarian.IdKomponen, Persentase = 30m },
                    new BobotNilai { IdMapel = mapel.IdMapel, IdKomponen = kompUTS.IdKomponen, Persentase = 30m },
                    new BobotNilai { IdMapel = mapel.IdMapel, IdKomponen = kompUAS.IdKomponen, Persentase = 40m }
                );
                await _context.SaveChangesAsync();
            }

            TempData["SuccessMessage"] = $"Mata pelajaran {mapel.NamaMapel} berhasil ditambahkan.";
            return RedirectToAction(nameof(Mapel));
        }

        [HttpGet]
        public async Task<IActionResult> EditMapel(int id)
        {
            var m = await _context.Mapel.FindAsync(id);
            if (m == null) return NotFound();

            var model = new MapelFormViewModel
            {
                IdMapel = m.IdMapel,
                KodeMapel = m.KodeMapel,
                NamaMapel = m.NamaMapel,
                Kelompok = m.Kelompok,
                IdJurusan = m.IdJurusan,
                Deskripsi = m.Deskripsi,
                Status = m.Status,
                JurusanList = new SelectList(await _context.Jurusan.OrderBy(j => j.Nama).ToListAsync(), "IdJurusan", "Nama", m.IdJurusan)
            };
            return View(model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> EditMapel(int id, MapelFormViewModel model)
        {
            if (id != model.IdMapel) return NotFound();

            var normalizedKode = model.KodeMapel.Trim().ToUpper();
            if (await _context.Mapel.IgnoreQueryFilters().AnyAsync(m => m.KodeMapel.ToUpper() == normalizedKode && m.IdMapel != id))
            {
                ModelState.AddModelError("KodeMapel", "Kode mapel sudah digunakan.");
            }

            if (!ModelState.IsValid)
            {
                model.JurusanList = new SelectList(await _context.Jurusan.OrderBy(j => j.Nama).ToListAsync(), "IdJurusan", "Nama", model.IdJurusan);
                return View(model);
            }

            var m = await _context.Mapel.FindAsync(id);
            if (m == null) return NotFound();

            m.KodeMapel = normalizedKode;
            m.NamaMapel = model.NamaMapel.Trim();
            m.Kelompok = model.Kelompok;
            m.IdJurusan = model.Kelompok == "Kejuruan" ? model.IdJurusan : null;
            m.Deskripsi = model.Deskripsi;
            m.Status = model.Status;

            _context.Mapel.Update(m);
            await _context.SaveChangesAsync();

            TempData["SuccessMessage"] = $"Mata pelajaran {m.NamaMapel} berhasil diperbarui.";
            return RedirectToAction(nameof(Mapel));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteMapel(int id)
        {
            var m = await _context.Mapel
                .Include(x => x.BobotNilaiList)
                .Include(x => x.PenugasanList)
                .FirstOrDefaultAsync(x => x.IdMapel == id);
            if (m == null) return NotFound();

            int userId = GetCurrentUserId();
            foreach (var bobot in m.BobotNilaiList)
            {
                _context.SoftDelete(bobot, userId);
            }
            foreach (var penugasan in m.PenugasanList)
            {
                _context.SoftDelete(penugasan, userId);
            }

            m.Status = "Nonaktif";
            _context.SoftDelete(m, userId);
            await _context.SaveChangesAsync();

            TempData["SuccessMessage"] = $"Mapel {m.NamaMapel} berhasil dihapus (soft delete).";
            return RedirectToAction(nameof(Mapel));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RestoreMapel(int id)
        {
            var m = await _context.Mapel.IgnoreQueryFilters()
                .Include(x => x.BobotNilaiList)
                .FirstOrDefaultAsync(x => x.IdMapel == id);
            if (m == null) return NotFound();

            _context.RestoreSoftDeleted(m);
            m.Status = "Aktif";
            foreach (var bobot in m.BobotNilaiList.Where(b => b.IsDeleted))
            {
                _context.RestoreSoftDeleted(bobot);
            }
            await _context.SaveChangesAsync();

            TempData["SuccessMessage"] = $"Mapel {m.NamaMapel} berhasil dipulihkan.";
            return RedirectToAction(nameof(Mapel), new { showDeleted = true });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> HardDeleteMapel(int id)
        {
            var m = await _context.Mapel.IgnoreQueryFilters()
                .Include(x => x.BobotNilaiList)
                .Include(x => x.PenugasanList)
                .Include(x => x.NilaiList)
                .Include(x => x.RekapNilaiList)
                .Include(x => x.KehadiranList)
                .FirstOrDefaultAsync(x => x.IdMapel == id);
            if (m == null) return NotFound();

            if (!m.IsDeleted)
            {
                TempData["ErrorMessage"] = "Hapus mata pelajaran terlebih dahulu (soft delete) sebelum menghapus permanen.";
                return RedirectToAction(nameof(Mapel));
            }

            _context.HardDeleteRange(m.KehadiranList);
            _context.HardDeleteRange(m.RekapNilaiList);
            _context.HardDeleteRange(m.NilaiList);
            _context.HardDeleteRange(m.PenugasanList);
            _context.HardDeleteRange(m.BobotNilaiList);
            _context.HardDelete(m);
            await _context.SaveChangesAsync();

            TempData["SuccessMessage"] = $"Mapel {m.NamaMapel} berhasil dihapus permanen dari database.";
            return RedirectToAction(nameof(Mapel), new { showDeleted = true });
        }

        // ==================== FR-05: MASTER DATA KELAS ====================
        public async Task<IActionResult> Kelas(bool showDeleted = false)
        {
            var query = showDeleted
                ? _context.Kelas.IgnoreQueryFilters().Where(k => k.IsDeleted)
                : _context.Kelas.AsQueryable();

            var list = await query
                .Include(k => k.Jurusan)
                .Include(k => k.WaliKelas)
                .Include(k => k.SiswaList)
                .OrderBy(k => k.NamaKelas)
                .ToListAsync();

            ViewBag.ShowDeleted = showDeleted;
            return View(list);
        }

        [HttpGet]
        public async Task<IActionResult> CreateKelas()
        {
            var assignedWaliIds = await _context.Kelas.Where(k => k.IdWaliKelas.HasValue).Select(k => k.IdWaliKelas!.Value).ToListAsync();
            var availableGurus = await _context.Guru.Where(g => !assignedWaliIds.Contains(g.IdGuru) && g.Status == "Aktif").OrderBy(g => g.Nama).ToListAsync();

            var model = new KelasFormViewModel
            {
                JurusanList = new SelectList(await _context.Jurusan.OrderBy(j => j.Nama).ToListAsync(), "IdJurusan", "Nama"),
                GuruList = new SelectList(availableGurus, "IdGuru", "Nama")
            };
            return View(model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CreateKelas(KelasFormViewModel model)
        {
            var normalizedNama = model.NamaKelas.Trim();
            var existingNama = await _context.Kelas.IgnoreQueryFilters().FirstOrDefaultAsync(k => k.NamaKelas == normalizedNama);
            if (existingNama != null)
            {
                ModelState.AddModelError("NamaKelas", existingNama.IsDeleted
                    ? "Nama kelas sudah ada pada data terhapus. Pulihkan data kelas lama jika ingin menggunakannya kembali."
                    : "Nama kelas sudah ada.");
            }

            if (model.IdWaliKelas.HasValue)
            {
                if (await _context.Kelas.AnyAsync(k => k.IdWaliKelas == model.IdWaliKelas.Value))
                {
                    ModelState.AddModelError("IdWaliKelas", "Guru ini sudah menjadi wali kelas untuk kelas lain.");
                }
            }

            if (!ModelState.IsValid)
            {
                var assignedWaliIds = await _context.Kelas.Where(k => k.IdWaliKelas.HasValue).Select(k => k.IdWaliKelas!.Value).ToListAsync();
                var availableGurus = await _context.Guru.Where(g => !assignedWaliIds.Contains(g.IdGuru) && g.Status == "Aktif").OrderBy(g => g.Nama).ToListAsync();
                model.JurusanList = new SelectList(await _context.Jurusan.OrderBy(j => j.Nama).ToListAsync(), "IdJurusan", "Nama", model.IdJurusan);
                model.GuruList = new SelectList(availableGurus, "IdGuru", "Nama", model.IdWaliKelas);
                return View(model);
            }

            var k = new Kelas
            {
                NamaKelas = normalizedNama,
                Tingkat = model.Tingkat,
                IdJurusan = model.IdJurusan,
                IdWaliKelas = model.IdWaliKelas,
                Status = model.Status
            };

            _context.Kelas.Add(k);

            // Jika guru ditugaskan sebagai wali kelas, pastikan role Pengguna-nya adalah WaliKelas
            if (model.IdWaliKelas.HasValue)
            {
                var guru = await _context.Guru.Include(g => g.Pengguna).FirstOrDefaultAsync(g => g.IdGuru == model.IdWaliKelas.Value);
                if (guru?.Pengguna != null)
                {
                    var roleWali = await _context.Roles.FirstAsync(r => r.NamaRole == "WaliKelas");
                    guru.Pengguna.IdRole = roleWali.IdRole;
                }
            }

            await _context.SaveChangesAsync();

            TempData["SuccessMessage"] = $"Kelas {k.NamaKelas} berhasil dibuat.";
            return RedirectToAction(nameof(Kelas));
        }

        [HttpGet]
        public async Task<IActionResult> EditKelas(int id)
        {
            var k = await _context.Kelas.FindAsync(id);
            if (k == null) return NotFound();

            var assignedWaliIds = await _context.Kelas.Where(x => x.IdWaliKelas.HasValue && x.IdKelas != id).Select(x => x.IdWaliKelas!.Value).ToListAsync();
            var availableGurus = await _context.Guru.Where(g => !assignedWaliIds.Contains(g.IdGuru) && g.Status == "Aktif").OrderBy(g => g.Nama).ToListAsync();

            var model = new KelasFormViewModel
            {
                IdKelas = k.IdKelas,
                NamaKelas = k.NamaKelas,
                Tingkat = k.Tingkat,
                IdJurusan = k.IdJurusan,
                IdWaliKelas = k.IdWaliKelas,
                Status = k.Status,
                JurusanList = new SelectList(await _context.Jurusan.OrderBy(j => j.Nama).ToListAsync(), "IdJurusan", "Nama", k.IdJurusan),
                GuruList = new SelectList(availableGurus, "IdGuru", "Nama", k.IdWaliKelas)
            };
            return View(model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> EditKelas(int id, KelasFormViewModel model)
        {
            if (id != model.IdKelas) return NotFound();

            var normalizedNama = model.NamaKelas.Trim();
            if (await _context.Kelas.IgnoreQueryFilters().AnyAsync(k => k.NamaKelas == normalizedNama && k.IdKelas != id))
            {
                ModelState.AddModelError("NamaKelas", "Nama kelas sudah digunakan.");
            }

            if (model.IdWaliKelas.HasValue)
            {
                if (await _context.Kelas.AnyAsync(k => k.IdWaliKelas == model.IdWaliKelas.Value && k.IdKelas != id))
                {
                    ModelState.AddModelError("IdWaliKelas", "Guru ini sudah menjadi wali kelas di rombel lain.");
                }
            }

            if (!ModelState.IsValid)
            {
                var assignedWaliIds = await _context.Kelas.Where(x => x.IdWaliKelas.HasValue && x.IdKelas != id).Select(x => x.IdWaliKelas!.Value).ToListAsync();
                var availableGurus = await _context.Guru.Where(g => !assignedWaliIds.Contains(g.IdGuru) && g.Status == "Aktif").OrderBy(g => g.Nama).ToListAsync();
                model.JurusanList = new SelectList(await _context.Jurusan.OrderBy(j => j.Nama).ToListAsync(), "IdJurusan", "Nama", model.IdJurusan);
                model.GuruList = new SelectList(availableGurus, "IdGuru", "Nama", model.IdWaliKelas);
                return View(model);
            }

            var k = await _context.Kelas.FindAsync(id);
            if (k == null) return NotFound();

            k.NamaKelas = normalizedNama;
            k.Tingkat = model.Tingkat;
            k.IdJurusan = model.IdJurusan;
            k.IdWaliKelas = model.IdWaliKelas;
            k.Status = model.Status;

            if (model.IdWaliKelas.HasValue)
            {
                var guru = await _context.Guru.Include(g => g.Pengguna).FirstOrDefaultAsync(g => g.IdGuru == model.IdWaliKelas.Value);
                if (guru?.Pengguna != null)
                {
                    var roleWali = await _context.Roles.FirstAsync(r => r.NamaRole == "WaliKelas");
                    guru.Pengguna.IdRole = roleWali.IdRole;
                }
            }

            _context.Kelas.Update(k);
            await _context.SaveChangesAsync();

            TempData["SuccessMessage"] = $"Kelas {k.NamaKelas} berhasil diperbarui.";
            return RedirectToAction(nameof(Kelas));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteKelas(int id)
        {
            var k = await _context.Kelas
                .Include(x => x.SiswaList)
                .Include(x => x.PenugasanList)
                .FirstOrDefaultAsync(x => x.IdKelas == id);
            if (k == null) return NotFound();

            if (k.SiswaList.Any())
            {
                TempData["ErrorMessage"] = $"Kelas {k.NamaKelas} tidak dapat dihapus karena masih memiliki {k.SiswaList.Count} siswa aktif.";
                return RedirectToAction(nameof(Kelas));
            }

            int userId = GetCurrentUserId();
            foreach (var p in k.PenugasanList)
            {
                _context.SoftDelete(p, userId);
            }

            k.IdWaliKelas = null;
            k.Status = "Nonaktif";
            _context.SoftDelete(k, userId);
            await _context.SaveChangesAsync();

            TempData["SuccessMessage"] = $"Kelas {k.NamaKelas} berhasil dihapus (soft delete).";
            return RedirectToAction(nameof(Kelas));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RestoreKelas(int id)
        {
            var k = await _context.Kelas.IgnoreQueryFilters().FirstOrDefaultAsync(x => x.IdKelas == id);
            if (k == null) return NotFound();

            _context.RestoreSoftDeleted(k);
            k.Status = "Aktif";
            await _context.SaveChangesAsync();

            TempData["SuccessMessage"] = $"Kelas {k.NamaKelas} berhasil dipulihkan.";
            return RedirectToAction(nameof(Kelas), new { showDeleted = true });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> HardDeleteKelas(int id)
        {
            var k = await _context.Kelas.IgnoreQueryFilters()
                .Include(x => x.SiswaList)
                .Include(x => x.PenugasanList)
                .FirstOrDefaultAsync(x => x.IdKelas == id);
            if (k == null) return NotFound();

            if (!k.IsDeleted)
            {
                TempData["ErrorMessage"] = "Hapus kelas terlebih dahulu (soft delete) sebelum menghapus permanen.";
                return RedirectToAction(nameof(Kelas));
            }

            if (k.SiswaList.Any())
            {
                TempData["ErrorMessage"] = $"Kelas {k.NamaKelas} tidak dapat dihapus permanen karena masih dirujuk oleh {k.SiswaList.Count} data siswa (termasuk data siswa di arsip). Hapus permanen siswa terkait terlebih dahulu.";
                return RedirectToAction(nameof(Kelas), new { showDeleted = true });
            }

            _context.HardDeleteRange(k.PenugasanList);
            _context.HardDelete(k);
            await _context.SaveChangesAsync();

            TempData["SuccessMessage"] = $"Kelas {k.NamaKelas} berhasil dihapus permanen dari database.";
            return RedirectToAction(nameof(Kelas), new { showDeleted = true });
        }

        // ==================== BOBOT NILAI (FR-08) ====================
        public async Task<IActionResult> Bobot()
        {
            var mapelList = await _context.Mapel
                .Include(m => m.BobotNilaiList)
                    .ThenInclude(b => b.KomponenNilai)
                .OrderBy(m => m.KodeMapel)
                .ToListAsync();

            var viewModels = new List<BobotMapelViewModel>();
            foreach (var m in mapelList)
            {
                var vm = new BobotMapelViewModel
                {
                    IdMapel = m.IdMapel,
                    KodeMapel = m.KodeMapel,
                    NamaMapel = m.NamaMapel,
                    BobotKehadiran = m.BobotNilaiList.FirstOrDefault(b => b.KomponenNilai?.NamaKomponen == "Kehadiran")?.Persentase ?? 0m,
                    BobotHarian = m.BobotNilaiList.FirstOrDefault(b => b.KomponenNilai?.NamaKomponen == "Harian")?.Persentase ?? 30m,
                    BobotUTS = m.BobotNilaiList.FirstOrDefault(b => b.KomponenNilai?.NamaKomponen == "UTS")?.Persentase ?? 30m,
                    BobotUAS = m.BobotNilaiList.FirstOrDefault(b => b.KomponenNilai?.NamaKomponen == "UAS")?.Persentase ?? 40m
                };
                viewModels.Add(vm);
            }

            return View(viewModels);
        }

        [HttpGet]
        public async Task<IActionResult> EditBobot(int idMapel)
        {
            var m = await _context.Mapel
                .Include(x => x.BobotNilaiList)
                    .ThenInclude(b => b.KomponenNilai)
                .FirstOrDefaultAsync(x => x.IdMapel == idMapel);

            if (m == null) return NotFound();

            var vm = new BobotMapelViewModel
            {
                IdMapel = m.IdMapel,
                KodeMapel = m.KodeMapel,
                NamaMapel = m.NamaMapel,
                BobotKehadiran = m.BobotNilaiList.FirstOrDefault(b => b.KomponenNilai?.NamaKomponen == "Kehadiran")?.Persentase ?? 0m,
                BobotHarian = m.BobotNilaiList.FirstOrDefault(b => b.KomponenNilai?.NamaKomponen == "Harian")?.Persentase ?? 30m,
                BobotUTS = m.BobotNilaiList.FirstOrDefault(b => b.KomponenNilai?.NamaKomponen == "UTS")?.Persentase ?? 30m,
                BobotUAS = m.BobotNilaiList.FirstOrDefault(b => b.KomponenNilai?.NamaKomponen == "UAS")?.Persentase ?? 40m
            };

            return View(vm);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> EditBobot(BobotMapelViewModel model)
        {
            decimal total = model.BobotKehadiran + model.BobotHarian + model.BobotUTS + model.BobotUAS;
            if (total != 100m)
            {
                ModelState.AddModelError(string.Empty, $"Total bobot harus tepat 100%. Saat ini: {total}% (Kehadiran {model.BobotKehadiran}%, Harian {model.BobotHarian}%, UTS {model.BobotUTS}%, UAS {model.BobotUAS}%)");
                return View(model);
            }

            var kompKehadiran = await _context.KomponenNilai.FirstOrDefaultAsync(k => k.NamaKomponen == "Kehadiran");
            if (kompKehadiran == null)
            {
                kompKehadiran = new KomponenNilai
                {
                    NamaKomponen = "Kehadiran",
                    JenisPenilaian = "Kehadiran / Presensi Siswa",
                    BobotDefault = 0m
                };
                _context.KomponenNilai.Add(kompKehadiran);
                await _context.SaveChangesAsync();
            }

            var kompHarian = await _context.KomponenNilai.FirstAsync(k => k.NamaKomponen == "Harian");
            var kompUTS = await _context.KomponenNilai.FirstAsync(k => k.NamaKomponen == "UTS");
            var kompUAS = await _context.KomponenNilai.FirstAsync(k => k.NamaKomponen == "UAS");

            var bobots = await _context.BobotNilai.IgnoreQueryFilters().Where(b => b.IdMapel == model.IdMapel).ToListAsync();

            var bKehadiran = bobots.FirstOrDefault(b => b.IdKomponen == kompKehadiran.IdKomponen);
            if (bKehadiran != null)
            {
                _context.RestoreSoftDeleted(bKehadiran);
                bKehadiran.Persentase = model.BobotKehadiran;
            }
            else _context.BobotNilai.Add(new BobotNilai { IdMapel = model.IdMapel, IdKomponen = kompKehadiran.IdKomponen, Persentase = model.BobotKehadiran });

            var bHarian = bobots.FirstOrDefault(b => b.IdKomponen == kompHarian.IdKomponen);
            if (bHarian != null)
            {
                _context.RestoreSoftDeleted(bHarian);
                bHarian.Persentase = model.BobotHarian;
            }
            else _context.BobotNilai.Add(new BobotNilai { IdMapel = model.IdMapel, IdKomponen = kompHarian.IdKomponen, Persentase = model.BobotHarian });

            var bUTS = bobots.FirstOrDefault(b => b.IdKomponen == kompUTS.IdKomponen);
            if (bUTS != null)
            {
                _context.RestoreSoftDeleted(bUTS);
                bUTS.Persentase = model.BobotUTS;
            }
            else _context.BobotNilai.Add(new BobotNilai { IdMapel = model.IdMapel, IdKomponen = kompUTS.IdKomponen, Persentase = model.BobotUTS });

            var bUAS = bobots.FirstOrDefault(b => b.IdKomponen == kompUAS.IdKomponen);
            if (bUAS != null)
            {
                _context.RestoreSoftDeleted(bUAS);
                bUAS.Persentase = model.BobotUAS;
            }
            else _context.BobotNilai.Add(new BobotNilai { IdMapel = model.IdMapel, IdKomponen = kompUAS.IdKomponen, Persentase = model.BobotUAS });

            await _context.SaveChangesAsync();

            // Hitung ulang rekap pada periode aktif untuk mapel ini
            var periodeAktif = await _context.PeriodeAkademik.FirstOrDefaultAsync(p => p.Status == "Aktif");
            if (periodeAktif != null)
            {
                var siswaIds = await _context.RekapNilai
                    .Where(r => r.IdMapel == model.IdMapel && r.IdPeriode == periodeAktif.IdPeriode)
                    .Select(r => r.IdSiswa)
                    .Distinct()
                    .ToListAsync();
                foreach (var sId in siswaIds)
                {
                    await _nilaiService.HitungDanSimpanRekapAsync(sId, model.IdMapel, periodeAktif.IdPeriode);
                }
            }

            TempData["SuccessMessage"] = $"Bobot penilaian mapel {model.NamaMapel} berhasil diperbarui (Kehadiran {model.BobotKehadiran}%, Harian {model.BobotHarian}%, UTS {model.BobotUTS}%, UAS {model.BobotUAS}%).";
            return RedirectToAction(nameof(Bobot));
        }

        // ==================== PENUGASAN MENGAJAR ====================
        public async Task<IActionResult> Penugasan(int? kelasId, int? guruId, bool showDeleted = false)
        {
            var query = (showDeleted
                    ? _context.PenugasanMengajar.IgnoreQueryFilters().Where(p => p.IsDeleted)
                    : _context.PenugasanMengajar.AsQueryable())
                .Include(p => p.Guru)
                .Include(p => p.Mapel)
                .Include(p => p.Kelas)
                .Include(p => p.Periode)
                .AsQueryable();

            if (kelasId.HasValue && kelasId.Value > 0)
                query = query.Where(p => p.IdKelas == kelasId.Value);

            if (guruId.HasValue && guruId.Value > 0)
                query = query.Where(p => p.IdGuru == guruId.Value);

            ViewBag.KelasList = new SelectList(await _context.Kelas.OrderBy(k => k.NamaKelas).ToListAsync(), "IdKelas", "NamaKelas", kelasId);
            ViewBag.GuruList = new SelectList(await _context.Guru.OrderBy(g => g.Nama).ToListAsync(), "IdGuru", "Nama", guruId);
            ViewBag.ShowDeleted = showDeleted;

            var list = await query.OrderBy(p => p.Kelas!.NamaKelas).ThenBy(p => p.Mapel!.KodeMapel).ToListAsync();
            return View(list);
        }

        [HttpGet]
        public async Task<IActionResult> CreatePenugasan()
        {
            var periodeAktif = await _context.PeriodeAkademik.FirstOrDefaultAsync(p => p.Status == "Aktif")
                               ?? await _context.PeriodeAkademik.OrderByDescending(p => p.IdPeriode).FirstOrDefaultAsync();
            var model = new PenugasanFormViewModel
            {
                IdPeriode = periodeAktif?.IdPeriode ?? 0
            };
            await PopulatePenugasanSelectListsAsync(model);
            return View(model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CreatePenugasan(PenugasanFormViewModel model)
        {
            await ValidatePenugasanAsync(model);

            if (!ModelState.IsValid)
            {
                await PopulatePenugasanSelectListsAsync(model);
                return View(model);
            }

            // Jika penugasan identik pernah di-soft-delete, pulihkan baris yang sama agar tidak menabrak unique index
            var softDeletedMatch = await _context.PenugasanMengajar
                .IgnoreQueryFilters()
                .FirstOrDefaultAsync(p =>
                    p.IsDeleted &&
                    p.IdGuru == model.IdGuru &&
                    p.IdMapel == model.IdMapel &&
                    p.IdKelas == model.IdKelas &&
                    p.IdPeriode == model.IdPeriode);

            if (softDeletedMatch != null)
            {
                _context.RestoreSoftDeleted(softDeletedMatch);
            }
            else
            {
                _context.PenugasanMengajar.Add(new PenugasanMengajar
                {
                    IdGuru = model.IdGuru,
                    IdMapel = model.IdMapel,
                    IdKelas = model.IdKelas,
                    IdPeriode = model.IdPeriode
                });
            }

            await _context.SaveChangesAsync();

            TempData["SuccessMessage"] = "Penugasan mengajar berhasil ditambahkan.";
            return RedirectToAction(nameof(Penugasan));
        }

        [HttpGet]
        public async Task<IActionResult> EditPenugasan(int id)
        {
            var penugasan = await _context.PenugasanMengajar.FindAsync(id);
            if (penugasan == null) return NotFound();

            var model = new PenugasanFormViewModel
            {
                IdPenugasan = penugasan.IdPenugasan,
                IdGuru = penugasan.IdGuru,
                IdMapel = penugasan.IdMapel,
                IdKelas = penugasan.IdKelas,
                IdPeriode = penugasan.IdPeriode
            };

            await PopulatePenugasanSelectListsAsync(model);
            return View(model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> EditPenugasan(int id, PenugasanFormViewModel model)
        {
            if (id != model.IdPenugasan) return NotFound();

            var penugasan = await _context.PenugasanMengajar.FindAsync(id);
            if (penugasan == null) return NotFound();

            await ValidatePenugasanAsync(model, excludePenugasanId: id);

            if (!ModelState.IsValid)
            {
                await PopulatePenugasanSelectListsAsync(model);
                return View(model);
            }

            var softDeletedMatch = await _context.PenugasanMengajar
                .IgnoreQueryFilters()
                .FirstOrDefaultAsync(p =>
                    p.IsDeleted &&
                    p.IdPenugasan != id &&
                    p.IdGuru == model.IdGuru &&
                    p.IdMapel == model.IdMapel &&
                    p.IdKelas == model.IdKelas &&
                    p.IdPeriode == model.IdPeriode);

            if (softDeletedMatch != null)
            {
                _context.SoftDelete(penugasan, GetCurrentUserId());
                _context.RestoreSoftDeleted(softDeletedMatch);
            }
            else
            {
                penugasan.IdGuru = model.IdGuru;
                penugasan.IdMapel = model.IdMapel;
                penugasan.IdKelas = model.IdKelas;
                penugasan.IdPeriode = model.IdPeriode;
                _context.PenugasanMengajar.Update(penugasan);
            }

            await _context.SaveChangesAsync();

            TempData["SuccessMessage"] = "Penugasan mengajar berhasil diperbarui.";
            return RedirectToAction(nameof(Penugasan));
        }

        private async Task ValidatePenugasanAsync(PenugasanFormViewModel model, int? excludePenugasanId = null)
        {
            if (!await _context.Guru.AnyAsync(g => g.IdGuru == model.IdGuru))
            {
                ModelState.AddModelError(nameof(model.IdGuru), "Guru pengajar yang dipilih tidak ditemukan.");
            }

            if (!await _context.Mapel.AnyAsync(m => m.IdMapel == model.IdMapel))
            {
                ModelState.AddModelError(nameof(model.IdMapel), "Mata pelajaran yang dipilih tidak ditemukan.");
            }

            if (!await _context.Kelas.AnyAsync(k => k.IdKelas == model.IdKelas))
            {
                ModelState.AddModelError(nameof(model.IdKelas), "Kelas yang dipilih tidak ditemukan.");
            }

            if (!await _context.PeriodeAkademik.AnyAsync(p => p.IdPeriode == model.IdPeriode))
            {
                ModelState.AddModelError(nameof(model.IdPeriode), "Periode akademik yang dipilih tidak ditemukan.");
            }

            if (await _context.PenugasanMengajar.AnyAsync(p =>
                    (!excludePenugasanId.HasValue || p.IdPenugasan != excludePenugasanId.Value) &&
                    p.IdGuru == model.IdGuru &&
                    p.IdMapel == model.IdMapel &&
                    p.IdKelas == model.IdKelas &&
                    p.IdPeriode == model.IdPeriode))
            {
                ModelState.AddModelError(string.Empty, "Penugasan guru ini untuk kelas, mata pelajaran, dan periode tersebut sudah ada.");
            }
        }

        private async Task PopulatePenugasanSelectListsAsync(PenugasanFormViewModel model)
        {
            var guruList = await _context.Guru
                .Where(g => g.Status == "Aktif" || g.IdGuru == model.IdGuru)
                .OrderBy(g => g.Nama)
                .ToListAsync();
            var mapelList = await _context.Mapel
                .Where(m => m.Status == "Aktif" || m.IdMapel == model.IdMapel)
                .OrderBy(m => m.NamaMapel)
                .ToListAsync();
            var kelasList = await _context.Kelas
                .Where(k => k.Status == "Aktif" || k.IdKelas == model.IdKelas)
                .OrderBy(k => k.NamaKelas)
                .ToListAsync();
            var periodeList = await _context.PeriodeAkademik
                .OrderByDescending(p => p.IdPeriode)
                .ToListAsync();

            model.GuruList = new SelectList(guruList, "IdGuru", "Nama", model.IdGuru);
            model.MapelList = new SelectList(mapelList, "IdMapel", "NamaMapel", model.IdMapel);
            model.KelasList = new SelectList(kelasList, "IdKelas", "NamaKelas", model.IdKelas);
            model.PeriodeList = new SelectList(periodeList, "IdPeriode", "NamaPeriode", model.IdPeriode);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeletePenugasan(int id)
        {
            var p = await _context.PenugasanMengajar.FindAsync(id);
            if (p != null)
            {
                _context.SoftDelete(p, GetCurrentUserId());
                await _context.SaveChangesAsync();
                TempData["SuccessMessage"] = "Penugasan berhasil dihapus (soft delete).";
            }
            return RedirectToAction(nameof(Penugasan));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RestorePenugasan(int id)
        {
            var p = await _context.PenugasanMengajar.IgnoreQueryFilters()
                .Include(x => x.Guru)
                .Include(x => x.Mapel)
                .Include(x => x.Kelas)
                .Include(x => x.Periode)
                .FirstOrDefaultAsync(x => x.IdPenugasan == id);
            if (p == null) return NotFound();

            if (p.Guru?.IsDeleted == true || p.Mapel?.IsDeleted == true || p.Kelas?.IsDeleted == true || p.Periode?.IsDeleted == true)
            {
                TempData["ErrorMessage"] = "Penugasan tidak dapat dipulihkan karena guru, mapel, kelas, atau periode terkait masih berstatus terhapus.";
                return RedirectToAction(nameof(Penugasan), new { showDeleted = true });
            }

            _context.RestoreSoftDeleted(p);
            await _context.SaveChangesAsync();
            TempData["SuccessMessage"] = "Penugasan mengajar berhasil dipulihkan.";
            return RedirectToAction(nameof(Penugasan), new { showDeleted = true });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> HardDeletePenugasan(int id)
        {
            var p = await _context.PenugasanMengajar.IgnoreQueryFilters().FirstOrDefaultAsync(x => x.IdPenugasan == id);
            if (p == null) return NotFound();

            if (!p.IsDeleted)
            {
                TempData["ErrorMessage"] = "Hapus penugasan terlebih dahulu (soft delete) sebelum menghapus permanen.";
                return RedirectToAction(nameof(Penugasan));
            }

            _context.HardDelete(p);
            await _context.SaveChangesAsync();
            TempData["SuccessMessage"] = "Penugasan mengajar berhasil dihapus permanen dari database.";
            return RedirectToAction(nameof(Penugasan), new { showDeleted = true });
        }

        // ==================== MANAJEMEN PENGGUNA ====================
        public async Task<IActionResult> Pengguna(bool showDeleted = false)
        {
            var query = showDeleted
                ? _context.Pengguna.IgnoreQueryFilters().Where(p => p.IsDeleted)
                : _context.Pengguna.AsQueryable();

            var list = await query
                .Include(p => p.Role)
                .Include(p => p.Guru)
                .OrderBy(p => p.Role!.NamaRole)
                .ThenBy(p => p.Nama)
                .ToListAsync();

            ViewBag.ShowDeleted = showDeleted;
            return View(list);
        }

        [HttpGet]
        public async Task<IActionResult> CreatePengguna()
        {
            var model = new PenggunaFormViewModel
            {
                Status = "Aktif"
            };
            await LoadRoleListAsync(model);
            return View(model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CreatePengguna(PenggunaFormViewModel model)
        {
            model.Username = model.Username?.Trim() ?? string.Empty;
            model.Nama = model.Nama?.Trim() ?? string.Empty;
            model.NipNrg = model.NipNrg?.Trim();

            if (!string.IsNullOrWhiteSpace(model.Username))
            {
                var existingUser = await _context.Pengguna
                    .IgnoreQueryFilters()
                    .FirstOrDefaultAsync(p => p.Username.ToLower() == model.Username.ToLower());
                if (existingUser != null)
                {
                    ModelState.AddModelError("Username", existingUser.IsDeleted
                        ? "Username sudah terdaftar pada akun terhapus. Pulihkan akun lama jika ingin menggunakannya kembali."
                        : "Username sudah digunakan.");
                }
            }

            if (string.IsNullOrWhiteSpace(model.Password))
            {
                ModelState.AddModelError("Password", "Kata sandi wajib diisi untuk akun baru.");
            }
            else if (model.Password.Length < 8 || model.Password.Length > 100)
            {
                ModelState.AddModelError("Password", "Kata sandi harus terdiri dari 8 sampai 100 karakter.");
            }

            var role = await _context.Roles.FirstOrDefaultAsync(r => r.IdRole == model.IdRole);
            if (role == null)
            {
                ModelState.AddModelError(nameof(model.IdRole), "Peran yang dipilih tidak valid.");
            }
            else if (RequiresGuruProfile(role.NamaRole) && string.IsNullOrWhiteSpace(model.NipNrg))
            {
                ModelState.AddModelError(nameof(model.NipNrg), "NIP/NRG wajib diisi untuk akun Guru atau Wali Kelas.");
            }

            if (model.Status is not ("Aktif" or "Nonaktif"))
            {
                ModelState.AddModelError(nameof(model.Status), "Status akun tidak valid.");
            }

            if (role != null && RequiresGuruProfile(role.NamaRole) && !string.IsNullOrWhiteSpace(model.NipNrg) &&
                await _context.Guru.IgnoreQueryFilters().AnyAsync(g => g.NipNrg.ToLower() == model.NipNrg.ToLower()))
            {
                ModelState.AddModelError(nameof(model.NipNrg), "NIP/NRG sudah digunakan oleh akun guru lain.");
            }

            if (!ModelState.IsValid)
            {
                await LoadRoleListAsync(model);
                return View(model);
            }

            var pengguna = new Pengguna
            {
                Nama = model.Nama.Trim(),
                Username = model.Username,
                PasswordHash = BCrypt.Net.BCrypt.HashPassword(model.Password!),
                IdRole = model.IdRole,
                Status = model.Status,
                DibuatPada = DateTime.UtcNow
            };

            _context.Pengguna.Add(pengguna);
            await _context.SaveChangesAsync();

            if (role != null && RequiresGuruProfile(role.NamaRole))
            {
                _context.Guru.Add(new Guru
                {
                    IdPengguna = pengguna.IdPengguna,
                    NipNrg = model.NipNrg!,
                    Nama = pengguna.Nama,
                    Status = pengguna.Status
                });
                await _context.SaveChangesAsync();
            }

            TempData["SuccessMessage"] = $"Akun {pengguna.Nama} ({pengguna.Username}) berhasil dibuat.";
            return RedirectToAction(nameof(Pengguna));
        }

        [HttpGet]
        public async Task<IActionResult> EditPengguna(int id)
        {
            var pengguna = await _context.Pengguna
                .Include(p => p.Role)
                .Include(p => p.Guru)
                .FirstOrDefaultAsync(p => p.IdPengguna == id);

            if (pengguna == null) return NotFound();

            var model = new PenggunaFormViewModel
            {
                IdPengguna = pengguna.IdPengguna,
                Nama = pengguna.Nama,
                Username = pengguna.Username,
                IdRole = pengguna.IdRole,
                Status = pengguna.Status,
                NipNrg = pengguna.Guru?.NipNrg
            };
            await LoadRoleListAsync(model);
            return View(model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> EditPengguna(int id, PenggunaFormViewModel model)
        {
            var pengguna = await _context.Pengguna
                .Include(p => p.Role)
                .Include(p => p.Guru)
                .FirstOrDefaultAsync(p => p.IdPengguna == id);

            if (pengguna == null) return NotFound();

            model.IdPengguna = id;
            model.Nama = model.Nama?.Trim() ?? string.Empty;
            model.Username = model.Username?.Trim() ?? string.Empty;
            model.NipNrg = model.NipNrg?.Trim();

            if (!string.IsNullOrWhiteSpace(model.Username) && await _context.Pengguna.IgnoreQueryFilters().AnyAsync(p =>
                    p.IdPengguna != id && p.Username.ToLower() == model.Username.ToLower()))
            {
                ModelState.AddModelError(nameof(model.Username), "Username sudah digunakan oleh akun lain.");
            }

            var role = await _context.Roles.FirstOrDefaultAsync(r => r.IdRole == model.IdRole);
            if (role == null)
            {
                ModelState.AddModelError(nameof(model.IdRole), "Peran yang dipilih tidak valid.");
            }
            else if (RequiresGuruProfile(role.NamaRole) && string.IsNullOrWhiteSpace(model.NipNrg))
            {
                ModelState.AddModelError(nameof(model.NipNrg), "NIP/NRG wajib diisi untuk akun Guru atau Wali Kelas.");
            }

            if (model.Status is not ("Aktif" or "Nonaktif"))
            {
                ModelState.AddModelError(nameof(model.Status), "Status akun tidak valid.");
            }

            var currentUserId = GetCurrentUserId();
            if (pengguna.IdPengguna == currentUserId && (role?.NamaRole != "Admin" || model.Status != "Aktif"))
            {
                ModelState.AddModelError(string.Empty, "Akun administrator yang sedang digunakan tidak dapat dinonaktifkan atau diubah perannya.");
            }

            var kehilanganAksesAdmin = pengguna.Role?.NamaRole == "Admin" && pengguna.Status == "Aktif" &&
                (role?.NamaRole != "Admin" || model.Status != "Aktif");
            if (kehilanganAksesAdmin && await JumlahAdministratorAktifAsync() <= 1)
            {
                ModelState.AddModelError(string.Empty, "Perubahan ditolak karena harus ada minimal satu administrator aktif.");
            }

            if (role != null && RequiresGuruProfile(role.NamaRole) && !string.IsNullOrWhiteSpace(model.NipNrg) &&
                await _context.Guru.IgnoreQueryFilters().AnyAsync(g => g.NipNrg.ToLower() == model.NipNrg.ToLower() &&
                    (pengguna.Guru == null || g.IdGuru != pengguna.Guru.IdGuru)))
            {
                ModelState.AddModelError(nameof(model.NipNrg), "NIP/NRG sudah digunakan oleh akun guru lain.");
            }

            if (!ModelState.IsValid)
            {
                await LoadRoleListAsync(model);
                return View(model);
            }

            pengguna.Nama = model.Nama;
            pengguna.Username = model.Username;
            pengguna.IdRole = model.IdRole;
            pengguna.Status = model.Status;

            if (pengguna.Guru != null)
            {
                pengguna.Guru.Nama = pengguna.Nama;
                pengguna.Guru.Status = pengguna.Status;
            }

            if (role != null && RequiresGuruProfile(role.NamaRole))
            {
                if (pengguna.Guru == null)
                {
                    pengguna.Guru = new Guru
                    {
                        IdPengguna = pengguna.IdPengguna,
                        NipNrg = model.NipNrg!,
                        Nama = pengguna.Nama,
                        Status = pengguna.Status
                    };
                }
                else
                {
                    pengguna.Guru.NipNrg = model.NipNrg!;
                }
            }

            await _context.SaveChangesAsync();
            TempData["SuccessMessage"] = $"Data akun {pengguna.Username} berhasil diperbarui.";
            return RedirectToAction(nameof(Pengguna));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeletePengguna(int id)
        {
            var pengguna = await _context.Pengguna
                .Include(p => p.Role)
                .Include(p => p.Guru)
                    .ThenInclude(g => g!.KelasWali)
                .Include(p => p.Guru)
                    .ThenInclude(g => g!.PenugasanList)
                .FirstOrDefaultAsync(p => p.IdPengguna == id);

            if (pengguna == null) return NotFound();

            int currentUserId = GetCurrentUserId();
            if (pengguna.IdPengguna == currentUserId)
            {
                TempData["ErrorMessage"] = "Akun administrator yang sedang digunakan tidak dapat dihapus.";
                return RedirectToAction(nameof(Pengguna));
            }

            if (pengguna.Role?.NamaRole == "Admin" && pengguna.Status == "Aktif" && await JumlahAdministratorAktifAsync() <= 1)
            {
                TempData["ErrorMessage"] = "Akun administrator aktif terakhir tidak dapat dihapus.";
                return RedirectToAction(nameof(Pengguna));
            }

            if (pengguna.Guru != null)
            {
                if (pengguna.Guru.KelasWali != null)
                {
                    pengguna.Guru.KelasWali.IdWaliKelas = null;
                }

                foreach (var penugasan in pengguna.Guru.PenugasanList)
                {
                    _context.SoftDelete(penugasan, currentUserId);
                }

                pengguna.Guru.Status = "Nonaktif";
                _context.SoftDelete(pengguna.Guru, currentUserId);
            }

            pengguna.Status = "Nonaktif";
            _context.SoftDelete(pengguna, currentUserId);
            await _context.SaveChangesAsync();

            TempData["SuccessMessage"] = $"Akun {pengguna.Username} berhasil dihapus (soft delete).";
            return RedirectToAction(nameof(Pengguna));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RestorePengguna(int id)
        {
            var pengguna = await _context.Pengguna.IgnoreQueryFilters()
                .Include(p => p.Guru)
                .FirstOrDefaultAsync(p => p.IdPengguna == id);

            if (pengguna == null) return NotFound();

            _context.RestoreSoftDeleted(pengguna);
            pengguna.Status = "Aktif";

            if (pengguna.Guru != null)
            {
                _context.RestoreSoftDeleted(pengguna.Guru);
                pengguna.Guru.Status = "Aktif";
            }

            await _context.SaveChangesAsync();
            TempData["SuccessMessage"] = $"Akun {pengguna.Username} berhasil dipulihkan.";
            return RedirectToAction(nameof(Pengguna), new { showDeleted = true });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> HardDeletePengguna(int id)
        {
            var pengguna = await _context.Pengguna.IgnoreQueryFilters()
                .Include(p => p.Guru)
                    .ThenInclude(g => g!.PenugasanList)
                .Include(p => p.Guru)
                    .ThenInclude(g => g!.NilaiDiinputList)
                .Include(p => p.Guru)
                    .ThenInclude(g => g!.KehadiranList)
                .Include(p => p.Guru)
                    .ThenInclude(g => g!.KelasWali)
                .FirstOrDefaultAsync(p => p.IdPengguna == id);
            if (pengguna == null) return NotFound();

            if (!pengguna.IsDeleted)
            {
                TempData["ErrorMessage"] = "Hapus akun pengguna terlebih dahulu (soft delete) sebelum menghapus permanen.";
                return RedirectToAction(nameof(Pengguna));
            }

            if (await _context.LogPerubahanNilai.IgnoreQueryFilters().AnyAsync(l => l.IdPengguna == id) ||
                (pengguna.Guru != null && (pengguna.Guru.NilaiDiinputList.Any() || pengguna.Guru.KehadiranList.Any())))
            {
                TempData["ErrorMessage"] = $"Akun {pengguna.Username} tidak dapat dihapus permanen karena tercatat pada riwayat audit, nilai, atau kehadiran siswa.";
                return RedirectToAction(nameof(Pengguna), new { showDeleted = true });
            }

            if (pengguna.Guru != null)
            {
                if (pengguna.Guru.KelasWali != null)
                {
                    pengguna.Guru.KelasWali.IdWaliKelas = null;
                }
                _context.HardDeleteRange(pengguna.Guru.PenugasanList);
                _context.HardDelete(pengguna.Guru);
            }

            _context.HardDelete(pengguna);
            await _context.SaveChangesAsync();

            TempData["SuccessMessage"] = $"Akun {pengguna.Username} berhasil dihapus permanen dari database.";
            return RedirectToAction(nameof(Pengguna), new { showDeleted = true });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ToggleStatusPengguna(int id)
        {
            var pengguna = await _context.Pengguna
                .Include(p => p.Role)
                .FirstOrDefaultAsync(p => p.IdPengguna == id);
            if (pengguna != null)
            {
                if (pengguna.IdPengguna == GetCurrentUserId() && pengguna.Status == "Aktif")
                {
                    TempData["ErrorMessage"] = "Akun administrator yang sedang digunakan tidak dapat dinonaktifkan.";
                    return RedirectToAction(nameof(Pengguna));
                }

                if (pengguna.Role?.NamaRole == "Admin" && pengguna.Status == "Aktif" && await JumlahAdministratorAktifAsync() <= 1)
                {
                    TempData["ErrorMessage"] = "Administrator aktif terakhir tidak dapat dinonaktifkan.";
                    return RedirectToAction(nameof(Pengguna));
                }

                pengguna.Status = pengguna.Status == "Aktif" ? "Nonaktif" : "Aktif";
                await _context.SaveChangesAsync();
                TempData["SuccessMessage"] = $"Status akun {pengguna.Username} diubah menjadi {pengguna.Status}.";
            }
            return RedirectToAction(nameof(Pengguna));
        }

        [HttpGet]
        public async Task<IActionResult> PemulihanKataSandi()
        {
            var users = await _context.Pengguna
                .Include(p => p.Role)
                .OrderBy(p => p.Nama)
                .ToListAsync();
            return View(users);
        }

        [HttpGet]
        public async Task<IActionResult> ResetPasswordPengguna(int id)
        {
            var pengguna = await _context.Pengguna.FindAsync(id);
            if (pengguna == null) return NotFound();

            return View(new ResetPasswordViewModel
            {
                IdPengguna = pengguna.IdPengguna,
                Nama = pengguna.Nama,
                Username = pengguna.Username
            });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ResetPasswordPengguna(ResetPasswordViewModel model)
        {
            var pengguna = await _context.Pengguna.FindAsync(model.IdPengguna);
            if (pengguna == null) return NotFound();

            model.Nama = pengguna.Nama;
            model.Username = pengguna.Username;
            if (!ModelState.IsValid)
            {
                return View(model);
            }

            pengguna.PasswordHash = BCrypt.Net.BCrypt.HashPassword(model.KataSandiBaru);
            await _context.SaveChangesAsync();
            TempData["SuccessMessage"] = $"Kata sandi akun {pengguna.Username} berhasil diperbarui.";
            return RedirectToAction(nameof(Pengguna));
        }

        private async Task LoadRoleListAsync(PenggunaFormViewModel model)
        {
            var roles = await _context.Roles.OrderBy(r => r.NamaRole).ToListAsync();
            var roleOptions = roles.Select(role => new
            {
                role.IdRole,
                NamaRole = role.NamaRole switch
                {
                    "Admin" => "Administrator",
                    "WaliKelas" => "Wali Kelas",
                    _ => "Guru"
                }
            });
            model.RoleList = new SelectList(roleOptions, "IdRole", "NamaRole", model.IdRole);
        }

        private static bool RequiresGuruProfile(string roleName)
        {
            return roleName is "Guru" or "WaliKelas";
        }

        private int GetCurrentUserId()
        {
            return int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : 0;
        }

        private Task<int> JumlahAdministratorAktifAsync()
        {
            return _context.Pengguna.CountAsync(p => p.Status == "Aktif" && p.Role != null && p.Role.NamaRole == "Admin");
        }
    }
}
