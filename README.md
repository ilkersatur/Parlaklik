# Parlaklık ☀

Windows için görev çubuğu (bildirim alanı) tabanlı ekran parlaklığı ayarlama uygulaması.

- Dizüstü dahili ekranı (WMI) ve harici monitörleri (DDC/CI) ayrı ayrı veya birlikte ayarlar
- Tepsideki güneş simgesine sol tık → saatin üstünde kaydırıcılı panel
- Sağ tık → hazır ayarlar (%100 / %75 / %50 / %25 / %0), ekranları yeniden tara, Windows ile başlat, çıkış
- Kısayol: `Ctrl+Alt+PageUp` / `Ctrl+Alt+PageDown` (±%10)
- Monitör takılıp çıkarılınca otomatik yeniden tarar; açık/koyu görev çubuğuna göre simge rengi değişir

## Kurulum

Gereksinim: .NET 8 SDK

```powershell
powershell -ExecutionPolicy Bypass -File install.ps1
```

Betik uygulamayı derleyip `%LOCALAPPDATA%\Programs\Parlaklik` klasörüne kurar, Windows açılışına ekler,
masaüstüne ve Başlat menüsüne kısayol koyar.

Kaldırmak için:

```powershell
powershell -ExecutionPolicy Bypass -File install.ps1 -Uninstall
```

## Notlar

- Harici monitörün parlaklığı için monitörün kendi menüsünde **DDC/CI** açık olmalıdır.
- Uygulama zaten çalışırken masaüstü kısayoluna tıklamak paneli açar (ikinci kopya başlatılmaz).
- `--autostart` argümanıyla başlatıldığında panel açılmadan sadece tepsiye yerleşir.
