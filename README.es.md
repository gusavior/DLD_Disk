<p align="center">
  <a href="README.md">Português (Brasil)</a> • <a href="README.en.md">English</a> • <strong>Español</strong>
</p>

<p align="center">
  <img src="assets/logo.png" alt="Logo de DLD Disk" width="128" height="128" />
</p>

<h1 align="center">DLD Disk — <em>Don't Let Die Disk</em></h1>

<p align="center">
  <strong>Widget ultraligero para Windows 10/11 que monitorea el uso, el espacio libre y la salud real SMART/NVMe (incluyendo <em>Available Spare</em>) de tus discos antes de que se bloqueen en modo <em>solo lectura (Read-Only)</em>.</strong>
</p>

<p align="center">
  <img alt="Plataforma" src="https://img.shields.io/badge/Windows-10%20%7C%2011%20(x64)-0F172A?style=flat-square&logo=windows" />
  <img alt=".NET 8" src="https://img.shields.io/badge/.NET-8.0%20WPF-34D399?style=flat-square" />
  <img alt="Licencia" src="https://img.shields.io/badge/Licencia-MIT-1E293B?style=flat-square" />
  <img alt="Sin conexión" src="https://img.shields.io/badge/Privacidad-100%25%20Offline-059669?style=flat-square" />
</p>

---

## ¿Por qué existe DLD Disk?

Los SSD NVMe y SATA modernos pueden agotar silenciosamente sus **bloques de reserva (*Available Spare*)** y entrar de repente en modo **solo lectura (*Read-Only*)** sin ningún aviso previo de Windows. Incluso cuando una unidad ya falló o está bloqueada, el estado básico de Windows (`MSFT_PhysicalDisk`) suele seguir mostrando **`Healthy / OK`**.

**DLD Disk** (*Don't Let Die Disk*) resuelve este problema con un widget compacto y de mínimo consumo que lee directamente los registros SMART/NVMe del hardware mediante APIs Win32 y te avisa a tiempo.

---

## Capturas de Pantalla

<p align="center">
  <img src="assets/screenshots/DLD_Disk_Widget.png" alt="Widget flotante de DLD Disk" width="320" />
</p>

| Salud de Discos | Optimizador (Longevidad) |
| :---: | :---: |
| ![Salud de Discos](assets/screenshots/DLD_Disk_Aba1.png) | ![Optimizador](assets/screenshots/DLD_Disk_Aba2.png) |
| **Configuración** | **Acerca de** |
| ![Configuración](assets/screenshots/DLD_Disk_Aba3.png) | ![Acerca de](assets/screenshots/DLD_Disk_Aba4.png) |

---

## Características Principales

- **Widget compacto, elegante y reposicionable:** inicia en la esquina superior derecha, permite arrastrar libremente, elegir esquinas/monitor, bloquear posición, **13 temas visuales** (Oscuro, Claro, Windows, Carbono y Rojo, Grafito y Ámbar, Rosa Gamer, Blanco y Rosa, Negro y Verde, Vice City Neón y más), opacidad ajustable (40%–100%), fijación en el escritorio y **modo clic a través** (*click-through*) para juegos o trabajo.
- **Consumo mínimo de RAM y CPU:** C#/.NET 8 WPF + llamadas nativas Win32 (`DeviceIoControl` y `Pdh.dll`). Uso del disco cada 1,5s sin permisos de Administrador; espacio libre cada 30s; **salud SMART/NVMe solo al iniciar, cada 1 hora (opcional) y bajo demanda**.
- **Salud Compuesta real (sin falsa tranquilidad):** combina desgaste NVMe (`PercentageUsed`), bloques de reserva (`AvailableSpare` vs umbral), errores de medios (`MediaErrors`) y banderas críticas (`Read-Only`); en SATA analiza vida útil del SSD y sectores reasignados, pendientes e incorregibles. Si SMART no es accesible, muestra **`N/D`** con total transparencia.
- **Tendencia de Errores de Medios y Verificación NTFS (`/scan`):** muestra si los errores históricos NVMe están estables o aumentando, e incluye verificación rápida en línea (`chkdsk /scan`, solo lectura y sin reiniciar) desde la pestaña de Salud.
- **Optimizador de Longevidad 100% opcional y reversible:** TRIM, Hibernación (`hiberfil.sys`), marca de último acceso NTFS, exclusión instantánea de búsqueda en SSD secundarios (`ISearchCrawlScopeManager`, protegiendo `C:`) y SysMain — cada ajuste guarda el valor original para revertir en 1 clic.
- **Multilenguaje en tiempo real (8 idiomas):** Português (Brasil), English, Español, Français, Italiano, Deutsch, 日本語 y Русский (automático según Windows o cambio instantáneo en Configuración).
- **100% sin conexión y cero telemetría:** ningún dato sale de tu equipo.

---

## Instalación

### Opción 1 — GitHub Releases (ZIP Portátil — Gratuito)
1. Descarga `DLD-Disk-*-win-x64-portable.zip` desde [Releases](https://github.com/gusavior/DLD_Disk/releases) (no requiere instalar .NET manualmente).
2. Extrae en una carpeta fija (en equipos multiusuario, usa una carpeta protegida como `C:\Program Files\DLD_Disk` si activas la tarea horaria) y ejecuta `DLD.Widget.exe`.
3. Haz clic en **Activar** en el widget (o en **Configuración → Activar Monitoreo cada 1h**) para autorizar la lectura SMART/NVMe.

### Opción 2 — Microsoft Store
También puedes descargar e instalar **DLD Disk** gratis directamente desde la **Microsoft Store** en Windows 10/11 (instalación en 1 clic y actualizaciones automáticas) — solo busca **`DLD Disk`** en la tienda.

### Compilar desde el Código Fuente

Requisitos: Windows 10/11 (x64) y [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0).

```powershell
git clone https://github.com/gusavior/DLD_Disk.git
cd DLD_Disk
dotnet test DLD_Disk.sln
powershell -NoProfile -ExecutionPolicy Bypass -File packaging\build-release.ps1 -Version 1.3.0
```

---

## Apoya el Proyecto (Ko-fi y LivePix)

**DLD Disk** es gratuito, sin anuncios y de código abierto bajo licencia MIT, mantenido de forma independiente. Si te ayudó a proteger tus SSD y tus datos, puedes apoyar su desarrollo en los cards de abajo:

<p align="center">
  <a href="https://ko-fi.com/gusame" target="_blank">
    <img src="assets/cards/apoio-kofi.png" alt="Apoyo Internacional — Ko-fi" width="270" />
  </a>
  &nbsp;
  <a href="https://livepix.gg/gusame" target="_blank">
    <img src="assets/cards/apoio-unico.png" alt="Apoyo Único — LivePix (Brasil)" width="270" />
  </a>
  &nbsp;
  <a href="https://livepix.gg/gusame/assinatura" target="_blank">
    <img src="assets/cards/apoio-mensal.png" alt="Apoyo Mensual — LivePix (Brasil)" width="270" />
  </a>
</p>

- **Apoyo internacional (Ko-fi):** https://ko-fi.com/gusame
- **Apoyo puntual (LivePix — Brasil):** https://livepix.gg/gusame
- **Suscripción mensual (LivePix — Brasil):** https://livepix.gg/gusame/assinatura

---

## Licencia

Distribuido bajo licencia **MIT**. Consulta [LICENSE](LICENSE) y [PRIVACY.md](PRIVACY.md).
