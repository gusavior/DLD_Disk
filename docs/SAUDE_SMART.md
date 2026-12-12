# Como Funciona a Saúde Composta e a Leitura SMART/NVMe

O Windows padrão (`MSFT_PhysicalDisk`) frequentemente mantém o status `Healthy` até o momento em que o SSD entra em modo **somente leitura (*Read-Only*)**. O **DLD Disk** resolve isso lendo diretamente os registros de telemetria da controladora via Win32 (`DeviceIoControl`).

---

## 1. Discos NVMe (Log Page `0x02`)

Lidos via `IOCTL_STORAGE_QUERY_PROPERTY` (`StorageDeviceProtocolSpecificProperty`, `ProtocolTypeNvme`, `NVMeDataTypeLogPage`, página `0x02`, 512 bytes):

| Campo NVMe | Offset | O que indica |
| :--- | :--- | :--- |
| `CriticalWarning` | Byte `0` | Bit `0x01`: blocos reserva abaixo do limiar; `0x02`: temperatura crítica; `0x04`: confiabilidade degradada; `0x08`: mídia em modo **Read-Only**; `0x10`: falha no backup de memória volátil. |
| `CompositeTemperature` | Bytes `1–2` | Temperatura composta em Kelvin (`°C = K - 273`). |
| `AvailableSpare` | Byte `3` | Porcentagem restante de blocos reserva (0–100%). |
| `AvailableSpareThreshold` | Byte `4` | Limiar definido pelo fabricante (geralmente `10%`). |
| `PercentageUsed` | Byte `5` | Estimativa de vida útil consumida pelo desgaste NAND (0–255%). |
| `DataUnitsWritten` | Bytes `48–63` | Unidades de 512.000 bytes gravadas (usado para calcular TBW e ritmo diário). |
| `PowerOnHours` | Bytes `128–143` | Total de horas ligado. |
| `MediaErrors` | Bytes `160–175` | Erros de mídia/integridade não recuperados. |

### Fórmula NVMe no DLD Disk

1. **Score de desgaste:** `wearScore = clamp(100 - PercentageUsed, 0, 100)`
2. **Score de blocos reserva (*Available Spare*):**
   - Se `AvailableSpareThreshold` for `0` ou `>= 100`: usa `AvailableSpare` diretamente.
   - Se `AvailableSpare <= AvailableSpareThreshold`: `spareScore = min(15, AvailableSpare)`.
   - Caso contrário: normaliza a margem acima do limiar:
     ```
     spareScore = round(((AvailableSpare - Threshold) / (100 - Threshold)) * 100)
     ```
   - Assim, um SSD cujo `AvailableSpare` caiu para `30%` (com limiar `10%`) já mostra `spareScore = 22%` e dispara alerta **muito antes** de travar em *Read-Only*.
3. **Penalidade por erros de mídia (`MediaErrors`):** `1–10` → `-10%`, `11–100` → `-25%`, `>100` → `-40%`.
4. **Composição:** `min(wearScore, spareScore) - mediaPenalty`, com **tetos críticos (*Hard Caps*)**:
   - `CriticalWarning & 0x08` ou `IOCTL_DISK_IS_WRITABLE` = *Write Protect* → **`0%`** e alerta crítico **Read-Only**.
   - `CriticalWarning & 0x01` ou `AvailableSpare <= Threshold` → teto máximo **`15%`**.
   - `CriticalWarning & 0x04` → teto máximo **`20%`**.

---

## 2. Discos SATA (SSD e HDD)

Lidos via `SMART_RCV_DRIVE_DATA` (`0x0007C088`) com fallback para `IOCTL_ATA_PASS_THROUGH` (`0x0004D02C`):

- **Desgaste SSD SATA:** usa o primeiro atributo disponível em ordem de prioridade: `0xE7` (*SSD Life Left*), `0xCA`, `0xAD`, `0xE9` ou `0xB1`.
- **Integridade de setores:**
  - `0xC6` (*Offline Uncorrectable*) > 0 → teto máximo `30%` + penalidade progressiva + alerta crítico.
  - `0xC5` (*Current Pending Sectors*) > 0 → teto máximo `45%` + penalidade progressiva + alerta crítico.
  - `0x05` (*Reallocated Sectors*) > 0 → penalidade progressiva (`-10` a `-70`).
- **Temperatura:** atributos `0xC2` / `0xBE`.

---

## 3. Quando o SMART Direto Não Está Disponível

Em discos USB externos sem passthrough ou arrays RAID proprietários (como Intel VMD/RST), o Windows não expõe `AvailableSpare` nem `CriticalWarning`. Para nunca dar uma falsa sensação de segurança, o DLD Disk exibe **`Saúde: N/D`** no widget (exceto se `IOCTL_DISK_IS_WRITABLE` confirmar *Read-Only*, caso em que marca **`0%`** imediatamente) e mostra eventuais informações parciais do WMI apenas na aba de **Detalhes**.
