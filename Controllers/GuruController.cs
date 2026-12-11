using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using SistemInformasiNilaiAkademik.Data;
using SistemInformasiNilaiAkademik.Models;
using SistemInformasiNilaiAkademik.ViewModels;
using SistemInformasiNilaiAkademik.Services;

namespace SistemInformasiNilaiAkademik.Controllers
{
    [Authorize(Roles = "Guru,WaliKelas")]
    public class GuruController : Controller
    {
        private readonly AppDbContext _context;
        private readonly INilaiService _nilaiService;

        public GuruController(AppDbContext context, INilaiService nilaiService)
        {
            _context = context;
            _nilaiService = nilaiService;
        }

        private int GetCurrentUserId()
        {
            var str = User.FindFirstValue(ClaimTypes.NameIdentifier);
            int.TryParse(str, out int id);
            return id;
        }

        private async Task<Guru?> GetCurrentGuruAsync()
        {
            var userId = GetCurrentUserId();
            return await _context.Guru.FirstOrDefaultAsync(g => g.IdPengguna == userId);
        }

        private async Task<PeriodeAkademik?> GetPeriodeAktifAsync()
        {
            return await _context.PeriodeAkademik.FirstOrDefaultAsync(p => p.Status == "Aktif")
                   ?? await _context.PeriodeAkademik.OrderByDescending(p => p.IdPeriode).FirstOrDefaultAsync();
        }

        // ==================== DASHBOARD GURU ====================
        public async Task<IActionResult> Index()
        {
            var guru = await GetCurrentGuruAsync();
            if (guru == null)
            {
                TempData["ErrorMessage"] = "Data profil guru tidak ditemukan.";
                return RedirectToAction("Login", "Account");
            }

            var periodeAktif = await GetPeriodeAktifAsync();
            int idPeriodeAktif = periodeAktif?.IdPeriode ?? 0;

            var penugasan = await _context.PenugasanMengajar
                .Include(p => p.Kelas)
                .Include(p => p.Mapel)
                .Include(p => p.Periode)
                .Where(p => p.IdGuru == guru.IdGuru && p.IdPeriode == idPeriodeAktif)
                .ToListAsync();

            var kelasIds = penugasan.Select(p => p.IdKelas).Distinct().ToList();
            var totalSiswa = await _context.Siswa.CountAsync(s => kelasIds.Contains(s.IdKelas) && s.Status == "Aktif");
            var totalNilai = await _context.Nilai.CountAsync(n => n.IdGuruPenginput == guru.IdGuru && n.IdPeriode == idPeriodeAktif);

            var userId = GetCurrentUserId();
            var riwayat = await _context.LogPerubahanNilai
                .Include(l => l.Nilai)
                    .ThenInclude(n => n!.Siswa)
                .Include(l => l.Nilai)
                    .ThenInclude(n => n!.Mapel)
                .Where(l => l.IdPengguna == userId && l.Nilai != null && l.Nilai.IdPeriode == idPeriodeAktif)
                .OrderByDescending(l => l.WaktuPerubahan)
                .Take(5)
                .ToListAsync();

            var vm = new GuruDashboardViewModel
            {
                NamaGuru = guru.Nama,
                Nip = guru.NipNrg,
                NamaPeriodeAktif = periodeAktif?.NamaPeriode ?? "Belum ada periode aktif",
                TotalKelasDiampu = kelasIds.Count,
                TotalMapelDiampu = penugasan.Select(p => p.IdMapel).Distinct().Count(),
                TotalSiswaDiampu = totalSiswa,
                TotalNilaiDiinput = totalNilai,
                PenugasanList = penugasan,
                RiwayatKoreksi = riwayat
            };

            return View(vm);
        }

        // ==================== FR-06: INPUT NILAI (Mendukung Tugas 1, 2, 3...) ====================
        [HttpGet]
        public async Task<IActionResult> InputNilai(int? idKelas, int? idMapel, int? idKomponen, string? namaTugas, string? tugasBaru)
        {
            var guru = await GetCurrentGuruAsync();
            if (guru == null) return Forbid();

            var periodeAktif = await GetPeriodeAktifAsync();
            int selectedPeriode = periodeAktif?.IdPeriode ?? 0;
            ViewBag.NamaPeriodeAktif = periodeAktif?.NamaPeriode ?? "Belum ada periode aktif";

            // Input hanya menampilkan penugasan di semester yang diaktifkan administrator.
            var penugasanList = await _context.PenugasanMengajar
                .Include(p => p.Kelas)
                .Include(p => p.Mapel)
                .Where(p => p.IdGuru == guru.IdGuru && p.IdPeriode == selectedPeriode)
                .ToListAsync();

            var distinctKelas = penugasanList.Select(p => p.Kelas!).DistinctBy(k => k.IdKelas).OrderBy(k => k.NamaKelas).ToList();
            int selectedKelas = idKelas ?? (distinctKelas.FirstOrDefault()?.IdKelas ?? 0);

            var availableMapel = penugasanList
                .Where(p => p.IdKelas == selectedKelas)
                .Select(p => p.Mapel!)
                .DistinctBy(m => m.IdMapel)
                .OrderBy(m => m.KodeMapel)
                .ToList();

            int selectedMapel = idMapel ?? (availableMapel.FirstOrDefault()?.IdMapel ?? 0);

            var komponenList = await _context.KomponenNilai.OrderBy(k => k.IdKomponen).ToListAsync();
            int selectedKomponen = idKomponen ?? (komponenList.FirstOrDefault()?.IdKomponen ?? 0);
            var selectedKompObj = komponenList.FirstOrDefault(k => k.IdKomponen == selectedKomponen);

            // Tentukan Nama Tugas (untuk Harian bisa Tugas 1, Tugas 2, dsb. Untuk UTS/UAS/Kehadiran bernilai nama komponen)
            string taskName = "Tugas 1";
            var existingTasks = new List<string>();
            var deletedTasks = new List<string>();

            if (selectedKelas > 0 && selectedMapel > 0 && selectedKomponen > 0)
            {
                if (selectedKompObj != null && selectedKompObj.NamaKomponen.Equals("Harian", StringComparison.OrdinalIgnoreCase))
                {
                    existingTasks = await _context.Nilai
                        .Where(n => n.IdMapel == selectedMapel && n.IdPeriode == selectedPeriode && n.IdKomponen == selectedKomponen && n.Siswa!.IdKelas == selectedKelas)
                        .Select(n => n.NamaTugas)
                        .Distinct()
                        .OrderBy(t => t)
                        .ToListAsync();

                    deletedTasks = await _context.Nilai
                        .IgnoreQueryFilters()
                        .Where(n => n.IsDeleted && n.IdMapel == selectedMapel && n.IdPeriode == selectedPeriode && n.IdKomponen == selectedKomponen && n.Siswa!.IdKelas == selectedKelas)
                        .Select(n => n.NamaTugas)
                        .Distinct()
                        .OrderBy(t => t)
                        .ToListAsync();

                    if (!existingTasks.Any())
                    {
                        existingTasks.Add("Tugas 1");
                    }

                    if (!string.IsNullOrWhiteSpace(tugasBaru))
                    {
                        taskName = tugasBaru.Trim();
                        if (!existingTasks.Contains(taskName))
                        {
                            existingTasks.Add(taskName);
                        }
                    }
                    else if (!string.IsNullOrWhiteSpace(namaTugas))
                    {
                        taskName = namaTugas.Trim();
                    }
                    else
                    {
                        taskName = existingTasks.First();
                    }
                }
                else
                {
                    taskName = selectedKompObj?.NamaKomponen ?? "Nilai";
                }
            }

            var vm = new InputNilaiFilterViewModel
            {
                IdKelas = selectedKelas,
                IdMapel = selectedMapel,
                IdPeriode = selectedPeriode,
                IdKomponen = selectedKomponen,
                NamaTugas = taskName,
                DaftarTugasAda = existingTasks,
                DaftarTugasTerhapus = deletedTasks,
                NamaKelas = distinctKelas.FirstOrDefault(k => k.IdKelas == selectedKelas)?.NamaKelas ?? "-",
                NamaMapel = availableMapel.FirstOrDefault(m => m.IdMapel == selectedMapel)?.NamaMapel ?? "-",
                NamaKomponen = selectedKompObj?.NamaKomponen ?? "-",
                NamaPeriode = periodeAktif?.NamaPeriode ?? "-"
            };

            ViewBag.KelasList = new SelectList(distinctKelas, "IdKelas", "NamaKelas", selectedKelas);
            ViewBag.MapelList = new SelectList(availableMapel, "IdMapel", "NamaMapel", selectedMapel);
            ViewBag.KomponenList = new SelectList(komponenList, "IdKomponen", "NamaKomponen", selectedKomponen);
            if (selectedKelas > 0 && selectedMapel > 0 && selectedKomponen > 0)
            {
                bool isAssigned = penugasanList.Any(p => p.IdKelas == selectedKelas && p.IdMapel == selectedMapel);
                if (!isAssigned)
                {
                    TempData["ErrorMessage"] = "Anda tidak memiliki penugasan untuk mengajar kelas dan mapel ini.";
                    return View(vm);
                }

                var siswaList = await _context.Siswa
                    .Where(s => s.IdKelas == selectedKelas && s.Status == "Aktif")
                    .OrderBy(s => s.NamaSiswa)
                    .ToListAsync();

                // Nilai tersimpan untuk tugas spesifik ini
                var nilaiTersimpan = await _context.Nilai
                    .Where(n => n.IdMapel == selectedMapel && n.IdPeriode == selectedPeriode && n.IdKomponen == selectedKomponen && n.NamaTugas == taskName)
                    .ToListAsync();

                foreach (var s in siswaList)
                {
                    var n = nilaiTersimpan.FirstOrDefault(x => x.IdSiswa == s.IdSiswa);
                    vm.SiswaNilaiList.Add(new SiswaNilaiItem
                    {
                        IdSiswa = s.IdSiswa,
                        Nis = s.Nis,
                        NamaSiswa = s.NamaSiswa,
                        IdNilai = n?.IdNilai,
                        NamaTugas = taskName,
                        NilaiAngka = n?.NilaiAngka,
                        DiubahPada = n?.DiubahPada
                    });
                }

                // Jika komponen Harian, buat rekap komparasi seluruh tugas harian
                if (selectedKompObj != null && selectedKompObj.NamaKomponen.Equals("Harian", StringComparison.OrdinalIgnoreCase))
                {
                    var allHarian = await _context.Nilai
                        .Where(n => n.IdMapel == selectedMapel && n.IdPeriode == selectedPeriode && n.IdKomponen == selectedKomponen && n.Siswa!.IdKelas == selectedKelas)
                        .ToListAsync();

                    foreach (var s in siswaList)
                    {
                        var row = new BarisRekapTugasHarian
                        {
                            IdSiswa = s.IdSiswa,
                            Nis = s.Nis,
                            NamaSiswa = s.NamaSiswa
                        };

                        var siswaHarian = allHarian.Where(x => x.IdSiswa == s.IdSiswa).ToList();
                        foreach (var task in existingTasks)
                        {
                            var match = siswaHarian.FirstOrDefault(x => x.NamaTugas == task);
                            if (match != null)
                            {
                                row.NilaiPerTugas[task] = match.NilaiAngka;
                            }
                        }

                        row.RataRataHarian = siswaHarian.Any() ? Math.Round(siswaHarian.Average(x => x.NilaiAngka), 2) : 0m;
                        vm.RingkasanTugasHarian.Add(row);
                    }
                }
            }

            return View(vm);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SimpanNilai(InputNilaiFilterViewModel model, Dictionary<int, decimal?> nilaiInputs)
        {
            var guru = await GetCurrentGuruAsync();
            if (guru == null) return Forbid();

            var periodeAktif = await GetPeriodeAktifAsync();
            if (periodeAktif == null)
            {
                TempData["ErrorMessage"] = "Belum ada periode akademik. Hubungi Administrator.";
                return RedirectToAction(nameof(InputNilai));
            }

            if (model.IdPeriode != periodeAktif.IdPeriode)
            {
                TempData["ErrorMessage"] = "Semester aktif telah berubah. Muat ulang halaman sebelum menyimpan nilai.";
                return RedirectToAction(nameof(InputNilai), new { idKelas = model.IdKelas, idMapel = model.IdMapel, idKomponen = model.IdKomponen });
            }

            bool isAssigned = await _context.PenugasanMengajar.AnyAsync(p =>
                p.IdGuru == guru.IdGuru && p.IdKelas == model.IdKelas && p.IdMapel == model.IdMapel && p.IdPeriode == periodeAktif.IdPeriode);

            if (!isAssigned)
            {
                TempData["ErrorMessage"] = "Otorisasi ditolak: Anda tidak ditugaskan untuk kelas dan mata pelajaran ini.";
                return RedirectToAction(nameof(InputNilai));
            }

            int countSaved = 0;
            var userId = GetCurrentUserId();
            string taskName = string.IsNullOrWhiteSpace(model.NamaTugas) ? "Tugas 1" : model.NamaTugas.Trim();

            var requestedStudentIds = nilaiInputs.Keys.ToList();
            var validStudentIds = await _context.Siswa
                .Where(s => requestedStudentIds.Contains(s.IdSiswa) && s.IdKelas == model.IdKelas && s.Status == "Aktif")
                .Select(s => s.IdSiswa)
                .ToListAsync();
            var validStudentIdSet = validStudentIds.ToHashSet();

            foreach (var kvp in nilaiInputs)
            {
                int idSiswa = kvp.Key;
                decimal? angka = kvp.Value;

                if (!angka.HasValue || !validStudentIdSet.Contains(idSiswa)) continue;

                // Sesuai SRS FR-06 & NFR-02: Validasi nilai berada di rentang 0-100
                if (angka.Value < 0 || angka.Value > 100)
                {
                    TempData["ErrorMessage"] = $"Gagal menyimpan: Nilai {angka.Value} berada di luar rentang valid 0–100.";
                    return RedirectToAction(nameof(InputNilai), new { idKelas = model.IdKelas, idMapel = model.IdMapel, idKomponen = model.IdKomponen, idPeriode = model.IdPeriode, namaTugas = taskName });
                }

                var existing = await _context.Nilai
                    .IgnoreQueryFilters()
                    .FirstOrDefaultAsync(n =>
                        n.IdSiswa == idSiswa &&
                        n.IdMapel == model.IdMapel &&
                        n.IdPeriode == periodeAktif.IdPeriode &&
                        n.IdKomponen == model.IdKomponen &&
                        n.NamaTugas == taskName);

                if (existing == null)
                {
                    var newNilai = new Nilai
                    {
                        IdSiswa = idSiswa,
                        IdMapel = model.IdMapel,
                        IdPeriode = periodeAktif.IdPeriode,
                        IdKomponen = model.IdKomponen,
                        NamaTugas = taskName,
                        NilaiAngka = angka.Value,
                        TanggalPenilaian = DateTime.UtcNow,
                        IdGuruPenginput = guru.IdGuru
                    };
                    _context.Nilai.Add(newNilai);
                }
                else
                {
                    if (existing.IsDeleted)
                    {
                        _context.RestoreSoftDeleted(existing);
                        if (existing.NilaiAngka != angka.Value)
                        {
                            _context.LogPerubahanNilai.Add(new LogPerubahanNilai
                            {
                                IdNilai = existing.IdNilai,
                                NilaiLama = existing.NilaiAngka,
                                NilaiBaru = angka.Value,
                                IdPengguna = userId,
                                WaktuPerubahan = DateTime.UtcNow,
                                Alasan = $"Pemulihan dan pembaruan nilai {taskName} melalui form input"
                            });
                        }
                        existing.NilaiAngka = angka.Value;
                        existing.DiubahPada = DateTime.UtcNow;
                        existing.IdGuruPenginput = guru.IdGuru;
                        _context.Nilai.Update(existing);
                    }
                    else if (existing.NilaiAngka != angka.Value)
                    {
                        _context.LogPerubahanNilai.Add(new LogPerubahanNilai
                        {
                            IdNilai = existing.IdNilai,
                            NilaiLama = existing.NilaiAngka,
                            NilaiBaru = angka.Value,
                            IdPengguna = userId,
                            WaktuPerubahan = DateTime.UtcNow,
                            Alasan = $"Pembaruan nilai {taskName} melalui form input"
                        });

                        existing.NilaiAngka = angka.Value;
                        existing.DiubahPada = DateTime.UtcNow;
                        existing.IdGuruPenginput = guru.IdGuru;
                        _context.Nilai.Update(existing);
                    }
                }
                countSaved++;
            }

            await _context.SaveChangesAsync();

            // Hitung ulang rekap nilai otomatis di background/service
            foreach (var sId in nilaiInputs.Keys)
            {
                if (validStudentIdSet.Contains(sId))
                    await _nilaiService.HitungDanSimpanRekapAsync(sId, model.IdMapel, periodeAktif.IdPeriode);
            }

            TempData["SuccessMessage"] = $"Berhasil menyimpan {countSaved} nilai ({taskName}) dan memperbarui rekap nilai akhir.";
            return RedirectToAction(nameof(InputNilai), new { idKelas = model.IdKelas, idMapel = model.IdMapel, idKomponen = model.IdKomponen, namaTugas = taskName });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> HapusTugas(int idKelas, int idMapel, int idPeriode, int idKomponen, string namaTugas)
        {
            var guru = await GetCurrentGuruAsync();
            if (guru == null) return Forbid();

            var periodeAktif = await GetPeriodeAktifAsync();
            if (periodeAktif == null || idPeriode != periodeAktif.IdPeriode)
            {
                TempData["ErrorMessage"] = "Semester aktif telah berubah. Muat ulang halaman sebelum menghapus tugas.";
                return RedirectToAction(nameof(InputNilai), new { idKelas, idMapel, idKomponen });
            }

            var isAssigned = await _context.PenugasanMengajar.AnyAsync(p =>
                p.IdGuru == guru.IdGuru && p.IdKelas == idKelas && p.IdMapel == idMapel && p.IdPeriode == periodeAktif.IdPeriode);
            if (!isAssigned) return Forbid();

            var records = await _context.Nilai
                .Where(n => n.IdMapel == idMapel && n.IdPeriode == periodeAktif.IdPeriode && n.IdKomponen == idKomponen && n.NamaTugas == namaTugas && n.Siswa!.IdKelas == idKelas)
                .ToListAsync();

            if (records.Any())
            {
                var siswaIds = records.Select(r => r.IdSiswa).Distinct().ToList();
                var userId = GetCurrentUserId();
                foreach (var record in records)
                {
                    _context.SoftDelete(record, userId);
                }
                await _context.SaveChangesAsync();

                foreach (var sId in siswaIds)
                {
                    await _nilaiService.HitungDanSimpanRekapAsync(sId, idMapel, periodeAktif.IdPeriode);
                }

                TempData["SuccessMessage"] = $"Tugas '{namaTugas}' berhasil dihapus (soft delete).";
            }

            return RedirectToAction(nameof(InputNilai), new { idKelas, idMapel, idKomponen });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RestoreTugas(int idKelas, int idMapel, int idPeriode, int idKomponen, string namaTugas)
        {
            var guru = await GetCurrentGuruAsync();
            if (guru == null) return Forbid();

            var isAssigned = await _context.PenugasanMengajar.AnyAsync(p =>
                p.IdGuru == guru.IdGuru && p.IdKelas == idKelas && p.IdMapel == idMapel && p.IdPeriode == idPeriode);
            if (!isAssigned) return Forbid();

            var records = await _context.Nilai
                .IgnoreQueryFilters()
                .Where(n => n.IsDeleted && n.IdMapel == idMapel && n.IdPeriode == idPeriode && n.IdKomponen == idKomponen && n.NamaTugas == namaTugas && n.Siswa!.IdKelas == idKelas)
                .ToListAsync();

            if (records.Any())
            {
                var siswaIds = records.Select(r => r.IdSiswa).Distinct().ToList();
                foreach (var record in records)
                {
                    _context.RestoreSoftDeleted(record);
                }
                await _context.SaveChangesAsync();

                foreach (var sId in siswaIds)
                {
                    await _nilaiService.HitungDanSimpanRekapAsync(sId, idMapel, idPeriode);
                }

                TempData["SuccessMessage"] = $"Tugas '{namaTugas}' berhasil dipulihkan.";
            }

            return RedirectToAction(nameof(InputNilai), new { idKelas, idMapel, idKomponen, namaTugas });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> HardDeleteTugas(int idKelas, int idMapel, int idPeriode, int idKomponen, string namaTugas)
        {
            var guru = await GetCurrentGuruAsync();
            if (guru == null) return Forbid();

            var isAssigned = await _context.PenugasanMengajar.AnyAsync(p =>
                p.IdGuru == guru.IdGuru && p.IdKelas == idKelas && p.IdMapel == idMapel && p.IdPeriode == idPeriode);
            if (!isAssigned) return Forbid();

            var records = await _context.Nilai
                .IgnoreQueryFilters()
                .Where(n => n.IsDeleted && n.IdMapel == idMapel && n.IdPeriode == idPeriode && n.IdKomponen == idKomponen && n.NamaTugas == namaTugas && n.Siswa!.IdKelas == idKelas)
                .ToListAsync();

            if (records.Any())
            {
                _context.HardDeleteRange(records);
                await _context.SaveChangesAsync();
                TempData["SuccessMessage"] = $"Tugas '{namaTugas}' berhasil dihapus permanen dari database.";
            }

            return RedirectToAction(nameof(InputNilai), new { idKelas, idMapel, idKomponen });
        }

        // ==================== FR-07: PERUBAHAN / KOREKSI NILAI ====================
        [HttpGet]
        public async Task<IActionResult> KoreksiNilai(int id)
        {
            var guru = await GetCurrentGuruAsync();
            if (guru == null) return Forbid();

            var periodeAktif = await GetPeriodeAktifAsync();
            var nilai = await _context.Nilai
                .Include(n => n.Siswa)
                .Include(n => n.Mapel)
                .Include(n => n.KomponenNilai)
                .FirstOrDefaultAsync(n => n.IdNilai == id);

            if (nilai == null) return NotFound();
            if (periodeAktif == null || nilai.IdPeriode != periodeAktif.IdPeriode || nilai.Siswa == null)
                return Forbid();

            var isAssigned = await _context.PenugasanMengajar.AnyAsync(p =>
                p.IdGuru == guru.IdGuru && p.IdKelas == nilai.Siswa.IdKelas &&
                p.IdMapel == nilai.IdMapel && p.IdPeriode == periodeAktif.IdPeriode);
            if (!isAssigned) return Forbid();

            var vm = new KoreksiNilaiViewModel
            {
                IdNilai = nilai.IdNilai,
                NamaSiswa = nilai.Siswa?.NamaSiswa ?? "-",
                NamaMapel = nilai.Mapel?.NamaMapel ?? "-",
                NamaKomponen = nilai.KomponenNilai?.NamaKomponen ?? "-",
                NamaTugas = nilai.NamaTugas,
                NilaiLama = nilai.NilaiAngka,
                NilaiBaru = nilai.NilaiAngka
            };

            return View(vm);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> KoreksiNilai(KoreksiNilaiViewModel model)
        {
            if (!ModelState.IsValid)
            {
                return View(model);
            }

            if (model.NilaiBaru < 0 || model.NilaiBaru > 100)
            {
                ModelState.AddModelError("NilaiBaru", "Nilai harus berada pada rentang 0–100.");
                return View(model);
            }

            var guru = await GetCurrentGuruAsync();
            if (guru == null) return Forbid();

            var periodeAktif = await GetPeriodeAktifAsync();
            var nilai = await _context.Nilai
                .Include(n => n.Siswa)
                .FirstOrDefaultAsync(n => n.IdNilai == model.IdNilai);
            if (nilai == null) return NotFound();
            if (periodeAktif == null || nilai.IdPeriode != periodeAktif.IdPeriode || nilai.Siswa == null)
                return Forbid();

            var isAssigned = await _context.PenugasanMengajar.AnyAsync(p =>
                p.IdGuru == guru.IdGuru && p.IdKelas == nilai.Siswa.IdKelas &&
                p.IdMapel == nilai.IdMapel && p.IdPeriode == periodeAktif.IdPeriode);
            if (!isAssigned) return Forbid();

            var userId = GetCurrentUserId();

            var log = new LogPerubahanNilai
            {
                IdNilai = nilai.IdNilai,
                NilaiLama = nilai.NilaiAngka,
                NilaiBaru = model.NilaiBaru,
                IdPengguna = userId,
                WaktuPerubahan = DateTime.UtcNow,
                Alasan = model.Alasan.Trim()
            };

            nilai.NilaiAngka = model.NilaiBaru;
            nilai.DiubahPada = DateTime.UtcNow;

            _context.LogPerubahanNilai.Add(log);
            _context.Nilai.Update(nilai);
            await _context.SaveChangesAsync();

            // Hitung ulang Rekap
            await _nilaiService.HitungDanSimpanRekapAsync(nilai.IdSiswa, nilai.IdMapel, nilai.IdPeriode);

            TempData["SuccessMessage"] = $"Perubahan nilai ({nilai.NamaTugas}) berhasil disimpan dan tercatat pada riwayat audit.";
            return RedirectToAction(nameof(RiwayatPerubahan));
        }

        public async Task<IActionResult> RiwayatPerubahan()
        {
            var userId = GetCurrentUserId();
            var periodeAktif = await GetPeriodeAktifAsync();
            int idPeriodeAktif = periodeAktif?.IdPeriode ?? 0;
            ViewBag.NamaPeriodeAktif = periodeAktif?.NamaPeriode ?? "Belum ada periode aktif";
            var list = await _context.LogPerubahanNilai
                .Include(l => l.Pengguna)
                .Include(l => l.Nilai)
                    .ThenInclude(n => n!.Siswa)
                        .ThenInclude(s => s!.Kelas)
                .Include(l => l.Nilai)
                    .ThenInclude(n => n!.Mapel)
                .Include(l => l.Nilai)
                    .ThenInclude(n => n!.KomponenNilai)
                .Where(l => l.IdPengguna == userId && l.Nilai != null && l.Nilai.IdPeriode == idPeriodeAktif)
                .OrderByDescending(l => l.WaktuPerubahan)
                .ToListAsync();

            return View(list);
        }

        // ==================== REKAP NILAI GURU (Daftar Tugas Harian Terperinci) ====================
        public async Task<IActionResult> RekapNilai(int? idKelas, int? idMapel)
        {
            var guru = await GetCurrentGuruAsync();
            if (guru == null) return Forbid();

            var periodeAktif = await GetPeriodeAktifAsync();
            int selectedPeriode = periodeAktif?.IdPeriode ?? 0;
            ViewBag.NamaPeriodeAktif = periodeAktif?.NamaPeriode ?? "Belum ada periode aktif";

            var penugasanList = await _context.PenugasanMengajar
                .Include(p => p.Kelas)
                .Include(p => p.Mapel)
                .Where(p => p.IdGuru == guru.IdGuru && p.IdPeriode == selectedPeriode)
                .ToListAsync();

            var distinctKelas = penugasanList.Select(p => p.Kelas!).DistinctBy(k => k.IdKelas).OrderBy(k => k.NamaKelas).ToList();
            int selectedKelas = idKelas ?? (distinctKelas.FirstOrDefault()?.IdKelas ?? 0);

            var availableMapel = penugasanList
                .Where(p => p.IdKelas == selectedKelas)
                .Select(p => p.Mapel!)
                .DistinctBy(m => m.IdMapel)
                .OrderBy(m => m.KodeMapel)
                .ToList();

            int selectedMapel = idMapel ?? (availableMapel.FirstOrDefault()?.IdMapel ?? 0);

            ViewBag.KelasList = new SelectList(distinctKelas, "IdKelas", "NamaKelas", selectedKelas);
            ViewBag.MapelList = new SelectList(availableMapel, "IdMapel", "NamaMapel", selectedMapel);

            var siswaList = await _context.Siswa
                .Where(s => s.IdKelas == selectedKelas && s.Status == "Aktif")
                .OrderBy(s => s.NamaSiswa)
                .ToListAsync();

            var nilaiRecords = await _context.Nilai
                .Include(n => n.KomponenNilai)
                .Where(n => n.IdMapel == selectedMapel && n.IdPeriode == selectedPeriode)
                .ToListAsync();

            var rekapRecords = await _context.RekapNilai
                .Where(r => r.IdMapel == selectedMapel && r.IdPeriode == selectedPeriode)
                .ToListAsync();

            // Cari seluruh daftar tugas harian yang pernah diinput untuk mapel ini
            var daftarNamaTugas = nilaiRecords
                .Where(n => n.KomponenNilai?.NamaKomponen == "Harian")
                .Select(n => n.NamaTugas)
                .Distinct()
                .OrderBy(t => t)
                .ToList();

            var bobotMapel = await _context.BobotNilai
                .Include(b => b.KomponenNilai)
                .Where(b => b.IdMapel == selectedMapel)
                .ToListAsync();

            ViewBag.BobotKehadiran = bobotMapel.FirstOrDefault(b => b.KomponenNilai?.NamaKomponen == "Kehadiran")?.Persentase ?? 0m;
            ViewBag.BobotHarian = bobotMapel.FirstOrDefault(b => b.KomponenNilai?.NamaKomponen == "Harian")?.Persentase ?? 30m;
            ViewBag.BobotUTS = bobotMapel.FirstOrDefault(b => b.KomponenNilai?.NamaKomponen == "UTS")?.Persentase ?? 30m;
            ViewBag.BobotUAS = bobotMapel.FirstOrDefault(b => b.KomponenNilai?.NamaKomponen == "UAS")?.Persentase ?? 40m;

            ViewBag.SiswaList = siswaList;
            ViewBag.NilaiRecords = nilaiRecords;
            ViewBag.RekapRecords = rekapRecords;
            ViewBag.DaftarNamaTugas = daftarNamaTugas;

            return View();
        }

        // ==================== DAFTAR HADIR & NILAI KEHADIRAN ====================
        private async Task<List<PenugasanMengajar>> GetAllowedAttendanceAssignmentsAsync(Guru guru, int idPeriode)
        {
            var kelasWali = User.IsInRole("WaliKelas")
                ? await _context.Kelas.FirstOrDefaultAsync(k => k.IdWaliKelas == guru.IdGuru)
                : null;

            return await _context.PenugasanMengajar
                .Include(p => p.Kelas)
                .Include(p => p.Mapel)
                .Where(p => p.IdPeriode == idPeriode && (p.IdGuru == guru.IdGuru || (kelasWali != null && p.IdKelas == kelasWali.IdKelas)))
                .ToListAsync();
        }

        private async Task SyncKehadiranKeNilaiAsync(int idKelas, int idMapel, int idPeriode, int idGuru)
        {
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

            var siswaList = await _context.Siswa
                .Where(s => s.IdKelas == idKelas && s.Status == "Aktif")
                .ToListAsync();

            var activeKehadiran = await _context.Kehadiran
                .Where(k => k.IdMapel == idMapel && k.IdPeriode == idPeriode && k.Siswa!.IdKelas == idKelas)
                .ToListAsync();

            var totalPertemuan = activeKehadiran
                .Select(k => k.Pertemuan)
                .Distinct()
                .Count();

            foreach (var siswa in siswaList)
            {
                var existingNilai = await _context.Nilai
                    .IgnoreQueryFilters()
                    .FirstOrDefaultAsync(n =>
                        n.IdSiswa == siswa.IdSiswa &&
                        n.IdMapel == idMapel &&
                        n.IdPeriode == idPeriode &&
                        n.IdKomponen == kompKehadiran.IdKomponen &&
                        n.NamaTugas == "Kehadiran");

                if (totalPertemuan == 0)
                {
                    if (existingNilai != null && !existingNilai.IsDeleted)
                    {
                        _context.SoftDelete(existingNilai, GetCurrentUserId());
                    }
                    continue;
                }

                var recordsSiswa = activeKehadiran.Where(k => k.IdSiswa == siswa.IdSiswa).ToList();
                int hadir = recordsSiswa.Count(k => k.StatusKehadiran == "Hadir");
                int izin = recordsSiswa.Count(k => k.StatusKehadiran == "Izin");
                int sakit = recordsSiswa.Count(k => k.StatusKehadiran == "Sakit");

                decimal skor = Math.Round(((hadir + 0.5m * (izin + sakit)) / totalPertemuan) * 100m, 2, MidpointRounding.AwayFromZero);
                if (skor > 100m) skor = 100m;
                if (skor < 0m) skor = 0m;

                if (existingNilai == null)
                {
                    _context.Nilai.Add(new Nilai
                    {
                        IdSiswa = siswa.IdSiswa,
                        IdMapel = idMapel,
                        IdPeriode = idPeriode,
                        IdKomponen = kompKehadiran.IdKomponen,
                        NamaTugas = "Kehadiran",
                        NilaiAngka = skor,
                        TanggalPenilaian = DateTime.UtcNow,
                        IdGuruPenginput = idGuru
                    });
                }
                else
                {
                    _context.RestoreSoftDeleted(existingNilai);
                    existingNilai.NilaiAngka = skor;
                    existingNilai.DiubahPada = DateTime.UtcNow;
                    existingNilai.IdGuruPenginput = idGuru;
                    _context.Nilai.Update(existingNilai);
                }
            }

            await _context.SaveChangesAsync();

            foreach (var siswa in siswaList)
            {
                await _nilaiService.HitungDanSimpanRekapAsync(siswa.IdSiswa, idMapel, idPeriode);
            }
        }

        [HttpGet]
        public async Task<IActionResult> DaftarHadir(int? idKelas, int? idMapel, string? pertemuan, string? pertemuanBaru, DateTime? tanggalBaru, bool showDeleted = false)
        {
            var guru = await GetCurrentGuruAsync();
            if (guru == null) return Forbid();

            var periodeAktif = await GetPeriodeAktifAsync();
            int selectedPeriode = periodeAktif?.IdPeriode ?? 0;

            var penugasanList = await GetAllowedAttendanceAssignmentsAsync(guru, selectedPeriode);
            var distinctKelas = penugasanList.Select(p => p.Kelas!).DistinctBy(k => k.IdKelas).OrderBy(k => k.NamaKelas).ToList();
            int selectedKelas = idKelas ?? (distinctKelas.FirstOrDefault()?.IdKelas ?? 0);

            var availableMapel = penugasanList
                .Where(p => p.IdKelas == selectedKelas)
                .Select(p => p.Mapel!)
                .DistinctBy(m => m.IdMapel)
                .OrderBy(m => m.KodeMapel)
                .ToList();
            int selectedMapel = idMapel ?? (availableMapel.FirstOrDefault()?.IdMapel ?? 0);

            ViewBag.KelasList = new SelectList(distinctKelas, "IdKelas", "NamaKelas", selectedKelas);
            ViewBag.MapelList = new SelectList(availableMapel, "IdMapel", "NamaMapel", selectedMapel);

            var vm = new DaftarHadirViewModel
            {
                IdKelas = selectedKelas,
                IdMapel = selectedMapel,
                IdPeriode = selectedPeriode,
                ShowDeleted = showDeleted,
                NamaKelas = distinctKelas.FirstOrDefault(k => k.IdKelas == selectedKelas)?.NamaKelas ?? "-",
                NamaMapel = availableMapel.FirstOrDefault(m => m.IdMapel == selectedMapel)?.NamaMapel ?? "-",
                NamaPeriode = periodeAktif?.NamaPeriode ?? "Belum ada periode aktif",
                Tanggal = tanggalBaru?.Date ?? DateTime.Today
            };

            if (selectedKelas > 0 && selectedMapel > 0 && selectedPeriode > 0)
            {
                bool isAllowed = penugasanList.Any(p => p.IdKelas == selectedKelas && p.IdMapel == selectedMapel);
                if (!isAllowed)
                {
                    TempData["ErrorMessage"] = "Anda tidak memiliki akses ke kelas dan mata pelajaran ini.";
                    return View(vm);
                }

                var bobotList = await _context.BobotNilai
                    .Include(b => b.KomponenNilai)
                    .Where(b => b.IdMapel == selectedMapel)
                    .ToListAsync();

                vm.BobotKehadiran = bobotList.FirstOrDefault(b => b.KomponenNilai?.NamaKomponen == "Kehadiran")?.Persentase ?? 0m;
                vm.BobotHarian = bobotList.FirstOrDefault(b => b.KomponenNilai?.NamaKomponen == "Harian")?.Persentase ?? 30m;
                vm.BobotUTS = bobotList.FirstOrDefault(b => b.KomponenNilai?.NamaKomponen == "UTS")?.Persentase ?? 30m;
                vm.BobotUAS = bobotList.FirstOrDefault(b => b.KomponenNilai?.NamaKomponen == "UAS")?.Persentase ?? 40m;

                var allRecords = await _context.Kehadiran
                    .IgnoreQueryFilters()
                    .Where(k => k.IdMapel == selectedMapel && k.IdPeriode == selectedPeriode && k.Siswa!.IdKelas == selectedKelas)
                    .ToListAsync();

                var activeRecords = allRecords.Where(k => !k.IsDeleted).ToList();
                var deletedRecords = allRecords.Where(k => k.IsDeleted).ToList();

                vm.DaftarPertemuanAda = activeRecords
                    .GroupBy(k => k.Pertemuan)
                    .Select(g => new PertemuanInfoItem { Pertemuan = g.Key, Tanggal = g.Max(x => x.Tanggal) })
                    .OrderBy(x => x.Pertemuan)
                    .ToList();

                vm.DaftarPertemuanTerhapus = deletedRecords
                    .GroupBy(k => k.Pertemuan)
                    .Select(g => new PertemuanInfoItem { Pertemuan = g.Key, Tanggal = g.Max(x => x.Tanggal) })
                    .OrderBy(x => x.Pertemuan)
                    .ToList();

                if (!vm.DaftarPertemuanAda.Any())
                {
                    vm.DaftarPertemuanAda.Add(new PertemuanInfoItem { Pertemuan = "Pertemuan 1", Tanggal = DateTime.Today });
                }

                string selectedPertemuan;
                if (!string.IsNullOrWhiteSpace(pertemuanBaru))
                {
                    selectedPertemuan = pertemuanBaru.Trim();
                    if (!vm.DaftarPertemuanAda.Any(p => p.Pertemuan.Equals(selectedPertemuan, StringComparison.OrdinalIgnoreCase)))
                    {
                        vm.DaftarPertemuanAda.Add(new PertemuanInfoItem
                        {
                            Pertemuan = selectedPertemuan,
                            Tanggal = tanggalBaru?.Date ?? DateTime.Today
                        });
                    }
                    vm.Tanggal = tanggalBaru?.Date ?? DateTime.Today;
                }
                else if (!string.IsNullOrWhiteSpace(pertemuan))
                {
                    selectedPertemuan = pertemuan.Trim();
                    var existingInfo = vm.DaftarPertemuanAda.FirstOrDefault(p => p.Pertemuan == selectedPertemuan);
                    if (existingInfo != null) vm.Tanggal = existingInfo.Tanggal;
                }
                else
                {
                    var first = vm.DaftarPertemuanAda.First();
                    selectedPertemuan = first.Pertemuan;
                    vm.Tanggal = first.Tanggal;
                }

                vm.Pertemuan = selectedPertemuan;

                var siswaList = await _context.Siswa
                    .Where(s => s.IdKelas == selectedKelas && s.Status == "Aktif")
                    .OrderBy(s => s.NamaSiswa)
                    .ToListAsync();

                var pertemuanRecords = activeRecords.Where(k => k.Pertemuan == selectedPertemuan).ToList();
                foreach (var s in siswaList)
                {
                    var rec = pertemuanRecords.FirstOrDefault(k => k.IdSiswa == s.IdSiswa);
                    vm.SiswaKehadiranList.Add(new SiswaKehadiranItem
                    {
                        IdSiswa = s.IdSiswa,
                        Nis = s.Nis,
                        NamaSiswa = s.NamaSiswa,
                        IdKehadiran = rec?.IdKehadiran,
                        StatusKehadiran = rec?.StatusKehadiran ?? "Hadir",
                        Keterangan = rec?.Keterangan
                    });
                }

                int totalPertemuanSaved = activeRecords.Select(k => k.Pertemuan).Distinct().Count();
                foreach (var s in siswaList)
                {
                    var rs = activeRecords.Where(k => k.IdSiswa == s.IdSiswa).ToList();
                    int h = rs.Count(k => k.StatusKehadiran == "Hadir");
                    int i = rs.Count(k => k.StatusKehadiran == "Izin");
                    int sk = rs.Count(k => k.StatusKehadiran == "Sakit");
                    int a = rs.Count(k => k.StatusKehadiran == "Alpa");
                    decimal skor = totalPertemuanSaved > 0
                        ? Math.Round(((h + 0.5m * (i + sk)) / totalPertemuanSaved) * 100m, 2, MidpointRounding.AwayFromZero)
                        : 0m;

                    vm.RingkasanKehadiran.Add(new RingkasanKehadiranSiswa
                    {
                        IdSiswa = s.IdSiswa,
                        Nis = s.Nis,
                        NamaSiswa = s.NamaSiswa,
                        Hadir = h,
                        Izin = i,
                        Sakit = sk,
                        Alpa = a,
                        TotalPertemuan = totalPertemuanSaved,
                        SkorKehadiran = skor
                    });
                }
            }

            return View(vm);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SimpanDaftarHadir(DaftarHadirViewModel model, Dictionary<int, string> statusInputs, Dictionary<int, string?> keteranganInputs)
        {
            var guru = await GetCurrentGuruAsync();
            if (guru == null) return Forbid();

            var periodeAktif = await GetPeriodeAktifAsync();
            if (periodeAktif == null || model.IdPeriode != periodeAktif.IdPeriode)
            {
                TempData["ErrorMessage"] = "Semester aktif telah berubah. Muat ulang halaman sebelum menyimpan daftar hadir.";
                return RedirectToAction(nameof(DaftarHadir), new { idKelas = model.IdKelas, idMapel = model.IdMapel });
            }

            var allowed = await GetAllowedAttendanceAssignmentsAsync(guru, periodeAktif.IdPeriode);
            if (!allowed.Any(p => p.IdKelas == model.IdKelas && p.IdMapel == model.IdMapel))
            {
                TempData["ErrorMessage"] = "Otorisasi ditolak: Anda tidak berhak mengisi daftar hadir untuk kelas dan mapel ini.";
                return RedirectToAction(nameof(DaftarHadir));
            }

            string pertemuan = string.IsNullOrWhiteSpace(model.Pertemuan) ? "Pertemuan 1" : model.Pertemuan.Trim();
            DateTime tanggal = model.Tanggal == default ? DateTime.Today : model.Tanggal.Date;

            var validStudentIds = (await _context.Siswa
                .Where(s => s.IdKelas == model.IdKelas && s.Status == "Aktif")
                .Select(s => s.IdSiswa)
                .ToListAsync()).ToHashSet();

            var allowedStatuses = new HashSet<string> { "Hadir", "Izin", "Sakit", "Alpa" };
            int saved = 0;

            foreach (var kvp in statusInputs)
            {
                int idSiswa = kvp.Key;
                if (!validStudentIds.Contains(idSiswa)) continue;

                string status = allowedStatuses.Contains(kvp.Value) ? kvp.Value : "Hadir";
                string? ket = keteranganInputs != null && keteranganInputs.TryGetValue(idSiswa, out var kVal)
                    ? kVal?.Trim()
                    : null;

                var existing = await _context.Kehadiran
                    .IgnoreQueryFilters()
                    .FirstOrDefaultAsync(k =>
                        k.IdSiswa == idSiswa &&
                        k.IdMapel == model.IdMapel &&
                        k.IdPeriode == periodeAktif.IdPeriode &&
                        k.Pertemuan == pertemuan);

                if (existing == null)
                {
                    _context.Kehadiran.Add(new Kehadiran
                    {
                        IdSiswa = idSiswa,
                        IdMapel = model.IdMapel,
                        IdPeriode = periodeAktif.IdPeriode,
                        IdGuru = guru.IdGuru,
                        Tanggal = tanggal,
                        Pertemuan = pertemuan,
                        StatusKehadiran = status,
                        Keterangan = ket,
                        DiinputPada = DateTime.UtcNow
                    });
                }
                else
                {
                    _context.RestoreSoftDeleted(existing);
                    existing.Tanggal = tanggal;
                    existing.StatusKehadiran = status;
                    existing.Keterangan = ket;
                    existing.IdGuru = guru.IdGuru;
                    existing.DiubahPada = DateTime.UtcNow;
                    _context.Kehadiran.Update(existing);
                }
                saved++;
            }

            await _context.SaveChangesAsync();
            await SyncKehadiranKeNilaiAsync(model.IdKelas, model.IdMapel, periodeAktif.IdPeriode, guru.IdGuru);

            TempData["SuccessMessage"] = $"Daftar hadir {pertemuan} untuk {saved} siswa berhasil disimpan dan disinkronkan ke nilai bobot Kehadiran.";
            return RedirectToAction(nameof(DaftarHadir), new { idKelas = model.IdKelas, idMapel = model.IdMapel, pertemuan });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> HapusPertemuan(int idKelas, int idMapel, int idPeriode, string pertemuan)
        {
            var guru = await GetCurrentGuruAsync();
            if (guru == null) return Forbid();

            var periodeAktif = await GetPeriodeAktifAsync();
            if (periodeAktif == null || idPeriode != periodeAktif.IdPeriode)
            {
                TempData["ErrorMessage"] = "Semester aktif telah berubah.";
                return RedirectToAction(nameof(DaftarHadir), new { idKelas, idMapel });
            }

            var allowed = await GetAllowedAttendanceAssignmentsAsync(guru, periodeAktif.IdPeriode);
            if (!allowed.Any(p => p.IdKelas == idKelas && p.IdMapel == idMapel)) return Forbid();

            var records = await _context.Kehadiran
                .Where(k => k.IdMapel == idMapel && k.IdPeriode == periodeAktif.IdPeriode && k.Pertemuan == pertemuan && k.Siswa!.IdKelas == idKelas)
                .ToListAsync();

            if (records.Any())
            {
                int userId = GetCurrentUserId();
                foreach (var r in records)
                {
                    _context.SoftDelete(r, userId);
                }
                await _context.SaveChangesAsync();
                await SyncKehadiranKeNilaiAsync(idKelas, idMapel, periodeAktif.IdPeriode, guru.IdGuru);
                TempData["SuccessMessage"] = $"Daftar hadir '{pertemuan}' berhasil dihapus (soft delete).";
            }

            return RedirectToAction(nameof(DaftarHadir), new { idKelas, idMapel });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RestorePertemuan(int idKelas, int idMapel, int idPeriode, string pertemuan)
        {
            var guru = await GetCurrentGuruAsync();
            if (guru == null) return Forbid();

            var allowed = await GetAllowedAttendanceAssignmentsAsync(guru, idPeriode);
            if (!allowed.Any(p => p.IdKelas == idKelas && p.IdMapel == idMapel)) return Forbid();

            var records = await _context.Kehadiran
                .IgnoreQueryFilters()
                .Where(k => k.IsDeleted && k.IdMapel == idMapel && k.IdPeriode == idPeriode && k.Pertemuan == pertemuan && k.Siswa!.IdKelas == idKelas)
                .ToListAsync();

            if (records.Any())
            {
                foreach (var r in records)
                {
                    _context.RestoreSoftDeleted(r);
                }
                await _context.SaveChangesAsync();
                await SyncKehadiranKeNilaiAsync(idKelas, idMapel, idPeriode, guru.IdGuru);
                TempData["SuccessMessage"] = $"Daftar hadir '{pertemuan}' berhasil dipulihkan dan nilai Kehadiran diperbarui.";
            }

            return RedirectToAction(nameof(DaftarHadir), new { idKelas, idMapel, showDeleted = true });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> HardDeletePertemuan(int idKelas, int idMapel, int idPeriode, string pertemuan)
        {
            var guru = await GetCurrentGuruAsync();
            if (guru == null) return Forbid();

            var allowed = await GetAllowedAttendanceAssignmentsAsync(guru, idPeriode);
            if (!allowed.Any(p => p.IdKelas == idKelas && p.IdMapel == idMapel)) return Forbid();

            var records = await _context.Kehadiran
                .IgnoreQueryFilters()
                .Where(k => k.IsDeleted && k.IdMapel == idMapel && k.IdPeriode == idPeriode && k.Pertemuan == pertemuan && k.Siswa!.IdKelas == idKelas)
                .ToListAsync();

            if (records.Any())
            {
                _context.HardDeleteRange(records);
                await _context.SaveChangesAsync();
                TempData["SuccessMessage"] = $"Daftar hadir '{pertemuan}' berhasil dihapus permanen dari database.";
            }

            return RedirectToAction(nameof(DaftarHadir), new { idKelas, idMapel, showDeleted = true });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SimpanBobotMapel(int idKelas, int idMapel, int idPeriode, string? pertemuan, decimal bobotKehadiran, decimal bobotHarian, decimal bobotUTS, decimal bobotUAS)
        {
            var guru = await GetCurrentGuruAsync();
            if (guru == null) return Forbid();

            var periodeAktif = await GetPeriodeAktifAsync();
            if (periodeAktif == null || idPeriode != periodeAktif.IdPeriode)
            {
                TempData["ErrorMessage"] = "Semester aktif telah berubah.";
                return RedirectToAction(nameof(DaftarHadir), new { idKelas, idMapel, pertemuan });
            }

            var allowed = await GetAllowedAttendanceAssignmentsAsync(guru, periodeAktif.IdPeriode);
            if (!allowed.Any(p => p.IdKelas == idKelas && p.IdMapel == idMapel)) return Forbid();

            if (bobotKehadiran < 0 || bobotHarian < 0 || bobotUTS < 0 || bobotUAS < 0)
            {
                TempData["ErrorMessage"] = "Persentase bobot tidak boleh bernilai negatif.";
                return RedirectToAction(nameof(DaftarHadir), new { idKelas, idMapel, pertemuan });
            }

            decimal total = bobotKehadiran + bobotHarian + bobotUTS + bobotUAS;
            if (total != 100m)
            {
                TempData["ErrorMessage"] = $"Total bobot harus tepat 100%. Saat ini: {total}% (Kehadiran {bobotKehadiran}%, Harian {bobotHarian}%, UTS {bobotUTS}%, UAS {bobotUAS}%).";
                return RedirectToAction(nameof(DaftarHadir), new { idKelas, idMapel, pertemuan });
            }

            var kompKehadiran = await _context.KomponenNilai.FirstOrDefaultAsync(k => k.NamaKomponen == "Kehadiran");
            if (kompKehadiran == null)
            {
                kompKehadiran = new KomponenNilai { NamaKomponen = "Kehadiran", JenisPenilaian = "Kehadiran / Presensi Siswa", BobotDefault = 0m };
                _context.KomponenNilai.Add(kompKehadiran);
                await _context.SaveChangesAsync();
            }

            var kompHarian = await _context.KomponenNilai.FirstAsync(k => k.NamaKomponen == "Harian");
            var kompUTS = await _context.KomponenNilai.FirstAsync(k => k.NamaKomponen == "UTS");
            var kompUAS = await _context.KomponenNilai.FirstAsync(k => k.NamaKomponen == "UAS");

            var bobots = await _context.BobotNilai.IgnoreQueryFilters().Where(b => b.IdMapel == idMapel).ToListAsync();
            void UpsertBobot(int idKomponen, decimal pct)
            {
                var b = bobots.FirstOrDefault(x => x.IdKomponen == idKomponen);
                if (b != null)
                {
                    _context.RestoreSoftDeleted(b);
                    b.Persentase = pct;
                }
                else
                {
                    _context.BobotNilai.Add(new BobotNilai { IdMapel = idMapel, IdKomponen = idKomponen, Persentase = pct });
                }
            }

            UpsertBobot(kompKehadiran.IdKomponen, bobotKehadiran);
            UpsertBobot(kompHarian.IdKomponen, bobotHarian);
            UpsertBobot(kompUTS.IdKomponen, bobotUTS);
            UpsertBobot(kompUAS.IdKomponen, bobotUAS);

            await _context.SaveChangesAsync();
            await SyncKehadiranKeNilaiAsync(idKelas, idMapel, periodeAktif.IdPeriode, guru.IdGuru);

            TempData["SuccessMessage"] = $"Bobot nilai diperbarui (Kehadiran {bobotKehadiran}%, Harian {bobotHarian}%, UTS {bobotUTS}%, UAS {bobotUAS}%) dan nilai akhir siswa dihitung ulang.";
            return RedirectToAction(nameof(DaftarHadir), new { idKelas, idMapel, pertemuan });
        }

        // ==================== FR-11: GRAFIK RATA-RATA KELAS ====================
        public async Task<IActionResult> Grafik(int? idKelas)
        {
            var guru = await GetCurrentGuruAsync();
            if (guru == null) return Forbid();

            var periodeAktif = await GetPeriodeAktifAsync();
            int selectedPeriode = periodeAktif?.IdPeriode ?? 0;

            var penugasanList = await _context.PenugasanMengajar
                .Include(p => p.Kelas)
                .Where(p => p.IdGuru == guru.IdGuru && p.IdPeriode == selectedPeriode)
                .ToListAsync();

            var distinctKelas = penugasanList.Select(p => p.Kelas!).DistinctBy(k => k.IdKelas).OrderBy(k => k.NamaKelas).ToList();
            int selectedKelas = idKelas ?? (distinctKelas.FirstOrDefault()?.IdKelas ?? 0);

            ViewBag.KelasList = new SelectList(distinctKelas, "IdKelas", "NamaKelas", selectedKelas);

            var grafikModel = await _nilaiService.GetGrafikKelasAsync(selectedKelas, selectedPeriode);
            return View(grafikModel);
        }
    }
}
