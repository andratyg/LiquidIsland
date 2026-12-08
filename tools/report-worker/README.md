# Penerima laporan masalah Tyg

Cloudflare Worker kecil yang menerima laporan error dan macet dari Tyg, lalu membuat atau memperbarui issue di repo GitHub **privat**. Token GitHub hanya ada di Worker; Tyg tidak pernah memegangnya.

Satu issue per sidik (fingerprint 12 karakter). Laporan berikutnya dengan sidik yang sama menambah hitungan `(×N)` di judul dan memberi komentar singkat. Issue yang sudah ditutup hanya dibuka lagi kalau laporan datang dari versi Tyg yang lebih baru daripada versi tertinggi yang pernah tercatat untuk sidik itu.

Batas: 5 laporan per alamat IP per jam, 200 per hari, badan maksimal 72 KB. Alamat IP hanya disimpan sebagai hash di KV dan dibuang setelah 2 jam. Balasan ke Tyg hanya `{"ok":true}` atau `{"ok":false}`.

## Pasang

1. Buat repo privat untuk laporan, misalnya `andratyg/tyg-laporan`.
2. Buat fine-grained personal access token di GitHub (Settings, Developer settings, Fine-grained tokens):
   - Repository access: hanya repo laporan tadi.
   - Permissions: **Issues: Read and write**. Metadata read-only ikut otomatis. Tidak perlu izin lain.
   - Beri tanggal kedaluwarsa, lalu catat kapan harus diperbarui.
3. Masuk ke Cloudflare dan buat KV:

   ```powershell
   cd tools\report-worker
   npx wrangler login
   npx wrangler kv namespace create REPORTS
   ```

   Salin `id` yang muncul ke `wrangler.toml`, menggantikan `GANTI_DENGAN_ID_KV`.
4. Simpan rahasia (diketik saat diminta, tidak masuk berkas):

   ```powershell
   npx wrangler secret put GITHUB_TOKEN
   npx wrangler secret put GITHUB_REPO
   ```

   `GITHUB_REPO` berisi `pemilik/nama`, misalnya `andratyg/tyg-laporan`.
5. Deploy:

   ```powershell
   npx wrangler deploy
   ```

   Alamatnya seperti `https://tyg-report.<subdomain>.workers.dev`.
6. Coba kirim satu laporan palsu:

   ```powershell
   curl.exe -s -X POST https://tyg-report.<subdomain>.workers.dev -H "content-type: application/json" --data-raw '{\"sidik\":\"000000000001\",\"kind\":\"error\",\"type\":\"System.Exception\",\"message\":\"uji\",\"frames\":[\"Tyg.Uji.Coba\"],\"version\":\"3.0.0\",\"os\":\"10.0.26100.0\",\"count\":1}'
   ```

   Balasan `{"ok":true}` dan satu issue baru berlabel `laporan` di repo privat. Tutup issue uji itu sesudahnya.
7. Isi alamatnya di `Reports.ReportUrl` (`src/Report.cs`), lalu rilis. Sebelum itu, satu komputer bisa mencoba lewat `report.url=<alamat>` di `settings.ini`.

## DNS yang diblokir

Beberapa ISP mengarahkan `*.workers.dev` ke server lain. Kalau kirim biasa tidak mendapat jawaban, Tyg menanyakan IP Worker ke DNS-over-HTTPS Cloudflare (`1.1.1.1`, lalu `1.0.0.1`), lalu tersambung langsung ke IP itu dengan TLS atas nama host asli. Sertifikat tetap diperiksa terhadap nama host, jadi server lain tidak bisa menyamar. Uji cepat dari mesin yang diblokir:

```powershell
curl.exe -s --resolve tyg-report.<subdomain>.workers.dev:443:<ip-dari-1.1.1.1> -X POST https://tyg-report.<subdomain>.workers.dev -d '{}'
```

Balasan `{"ok":false}` (400) berarti Worker terjangkau.

## Uji lokal

```powershell
cd tools\report-worker
node --test test.mjs
```

Tes memakai `fetch` dan KV tiruan, jadi tidak menyentuh GitHub atau Cloudflare.

## Catatan

- Dua laporan pertama dengan sidik sama yang tiba hampir bersamaan bisa membuat dua issue. Tutup salah satunya sebagai duplikat.
- Log Worker hanya mencatat status HTTP GitHub saat gagal, bukan isi laporan.
- Kalau token dicabut atau kedaluwarsa, Worker membalas 502 dan Tyg menyimpan laporannya untuk dicoba lagi (maksimal 5 kali).
