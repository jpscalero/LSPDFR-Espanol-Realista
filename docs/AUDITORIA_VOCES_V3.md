# Auditoría de semillas de voz v3

Medición pYIN a 16 kHz, 70–350 Hz, ventana de 2048 y salto de 256. Los umbrales son criterios de revisión acústica y no identifican el género de una persona. Se sustituyeron 11 semillas por umbral y una por similitud MFCC. La similitud tampoco demuestra identidad vocal. Las originales se conservan en cast_refs_bak.

| speaker_id | servicio | género declarado | mediana Hz | p10–p90 Hz | regenerada |
|---|---|---|---:|---|---|
| disp_f1 | dispatch_112 | F | 164.1 | 112.0–214.7 | N |
| disp_f2 | dispatch_112 | F | 191.2 | 107.0–243.2 | S |
| disp_f3 | dispatch_112 | F | 167.5 | 103.1–230.1 | S |
| disp_m1 | dispatch_112 | M | 139.2 | 120.5–283.3 | N |
| disp_m2 | dispatch_112 | M | 79.0 | 70.0–97.5 | N |
| disp_m3 | dispatch_112 | M | 100.1 | 72.1–138.4 | N |
| pol_z_m1 | police | M | 170.4 | 121.9–226.8 | N |
| pol_z_m2 | police | M | 121.9 | 81.8–175.5 | N |
| pol_z_m3 | police | M | 90.3 | 75.5–111.1 | S |
| pol_z_m4 | police | M | 139.2 | 112.8–193.9 | N |
| pol_z_f1 | police | F | 202.6 | 70.0–256.8 | N |
| pol_z_f2 | police | F | 208.6 | 156.2–243.8 | N |
| pol_z_f3 | police | F | 215.9 | 188.0–255.3 | S |
| pol_traf_m1 | police | M | 179.5 | 139.8–250.9 | N |
| pol_traf_f1 | police | F | 184.2 | 119.8–255.3 | N |
| pol_cmd_m1 | police | M | 113.7 | 92.4–135.4 | N |
| pol_cmd_f1 | police | F | 161.7 | 133.7–194.6 | N |
| pol_air_m1 | police | M | 115.0 | 83.7–156.2 | N |
| pol_uip_m1 | police | M | 167.5 | 98.0–208.3 | N |
| pol_sci_f1 | police | F | 217.2 | 158.1–283.3 | N |
| fire_cent_f1 | fire | F | 219.7 | 175.4–276.8 | N |
| fire_cmd_m1 | fire | M | 125.4 | 92.9–147.5 | N |
| fire_cmd_f1 | fire | F | 209.8 | 157.1–249.6 | S |
| fire_crew_m1 | fire | M | 154.4 | 99.9–188.4 | N |
| fire_crew_m2 | fire | M | 119.8 | 103.1–135.2 | N |
| fire_crew_f1 | fire | F | 211.0 | 171.6–238.2 | N |
| fire_aea_m1 | fire | M | 115.0 | 95.6–168.4 | S |
| fire_drv_m1 | fire | M | 114.4 | 79.6–154.4 | S |
| ems_coord_f1 | ems | F | 224.8 | 183.7–298.4 | S |
| ems_doc_m1 | ems | M | 97.9 | 81.8–139.2 | N |
| ems_doc_f1 | ems | F | 245.2 | 198.0–314.3 | N |
| ems_nur_f1 | ems | F | 250.9 | 196.8–298.4 | N |
| ems_tes_m1 | ems | M | 117.7 | 86.4–150.9 | S |
| ems_tes_m2 | ems | M | 104.9 | 87.7–123.2 | S |
| ems_tes_f1 | ems | F | 209.8 | 139.7–265.8 | N |
| ems_tes_f2 | ems | F | 209.8 | 162.7–305.3 | N |
| for_doc_m1 | forensics | M | 159.9 | 115.0–212.7 | N |
| for_doc_f1 | forensics | F | 190.1 | 170.4–259.3 | N |
| for_team_m1 | forensics | M | 122.6 | 100.7–170.4 | S |
| for_team_f1 | forensics | F | 199.1 | 171.4–264.3 | N |
| for_jud_m1 | forensics | M | 115.7 | 88.1–138.4 | N |
| for_drv_m1 | forensics | M | 128.4 | 100.1–166.8 | S |
| tow_cent_f1 | tow | F | 253.8 | 194.6–333.0 | N |
| tow_cent_m1 | tow | M | 112.4 | 93.4–151.4 | N |
| tow_urb_m1 | tow | M | 115.7 | 85.2–152.7 | N |
| tow_urb_f1 | tow | F | 184.7 | 119.0–241.0 | N |
| tow_hvy_m1 | tow | M | 107.3 | 91.8–131.4 | N |
| tow_hvy_m2 | tow | M | 173.4 | 152.7–228.0 | N |
