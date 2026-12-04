# -*- coding: utf-8 -*-
"""Genera el banco completo de audio táctico v2.0 en español neutro para ComunicacionTacticaES.dll
usando Edge Neural TTS + DSP v3.5 (audio_dsp_v3.py), incluyendo:
- Inicio de turno (diurno / nocturno / lluvia)
- Despacho, apoyo, paradas, consultas MDT (vehículo robado / orden de captura / licencia)
- Persecuciones en vivo (abandono a pie, visual perdida, velocidad, Ángel 1, 10-33 disparos)
- EMS (vivo / DOA con forense) y Bomberos (incluso detección proactiva) con calle/zona
- 14 conversaciones realistas entre patrullas y Central
"""
import asyncio
import os
import shutil
import sys
import tempfile

_pylibs = os.environ.get("PYLIBS_DIR", "")
for p in (
    _pylibs,
    os.path.dirname(os.path.abspath(__file__)),
):
    if p and os.path.isdir(p) and p not in sys.path:
        sys.path.insert(0, p)

import edge_tts
import miniaudio
import numpy as np
import audio_dsp_v3 as DSP

GTA = os.environ.get("GTAV_DIR", r"C:\Program Files (x86)\Steam\steamapps\common\Grand Theft Auto V")
OUT_DIR = os.path.join(GTA, "plugins", "LSPDFR", "ComunicacionTacticaES", "Audio")

# Voces neuronales neutras diferenciadas por personaje/indicativo
V_DISP = ("es-US-PalomaNeural", "+9%", "-1Hz")
V_1L18 = ("es-US-AlonsoNeural", "+8%", "+0Hz")
V_2A12 = ("es-MX-DaliaNeural", "+9%", "+2Hz")
V_3L14 = ("es-CO-GonzaloNeural", "+8%", "+0Hz")
V_2A21 = ("es-MX-JorgeNeural", "+8%", "-1Hz")
V_4A10 = ("es-CO-SalomeNeural", "+8%", "+1Hz")
V_SGT  = ("es-CL-LorenzoNeural", "+7%", "-2Hz")
V_MTR4 = ("es-MX-JorgeNeural", "+9%", "+1Hz")
V_K9   = ("es-EC-LuisNeural", "+8%", "-2Hz")
V_AIR  = ("es-CO-GonzaloNeural", "+10%", "+2Hz")
V_EMS_D = ("es-US-PalomaNeural", "+9%", "+2Hz")
V_MED  = ("es-MX-DaliaNeural", "+9%", "+0Hz")
V_FIR_D = ("es-US-AlonsoNeural", "+8%", "+0Hz")
V_CAP  = ("es-US-AlonsoNeural", "+8%", "-2Hz")

CLIPS = [
    # Inicio de turno (día / noche / lluvia)
    ("SHIFT_OPEN_UNIT_01.wav", "Unidad uno Lincoln dieciocho a Central, iniciando patrullaje en el sector, disponibles para asignaciones, diez-ocho.", V_1L18, "UNIT_GROUND", False),
    ("SHIFT_OPEN_UNIT_02.wav", "Aquí uno Lincoln dieciocho, salimos en servicio diez-ocho y cubriendo el cuadrante.", V_1L18, "UNIT_GROUND", False),
    ("SHIFT_OPEN_DISP_01.wav", "Recibido uno Lincoln dieciocho, diez-cuatro, registrado en servicio, buena guardia.", V_DISP, "DISPATCH_FULL", False),
    ("SHIFT_OPEN_DISP_02.wav", "Central recibido uno Lincoln dieciocho, quedan en línea como unidad disponible.", V_DISP, "DISPATCH_FULL", False),
    ("SHIFT_NIGHT_DISP_01.wav", "Recibido uno Lincoln dieciocho, bienvenido al turno nocturno, diez-cuatro y mantengan buena guardia.", V_DISP, "DISPATCH_FULL", False),
    ("WEATHER_RAIN_01.wav", "Recibido uno Lincoln dieciocho, diez-ocho. Extrema precaución por lluvia y pavimento húmedo en las autopistas.", V_DISP, "DISPATCH_FULL", False),

    # Callouts
    ("CALLOUT_ACK_UNIT_01.wav", "Uno Lincoln dieciocho recibido, respondemos Código tres al incidente.", V_1L18, "UNIT_GROUND", False),
    ("CALLOUT_ACK_UNIT_02.wav", "Recibido Central, uno Lincoln dieciocho en camino con prioridad.", V_1L18, "UNIT_GROUND", False),
    ("CALLOUT_ACK_UNIT_03.wav", "Uno Lincoln dieciocho enterado, procedemos diez-noventa y siete al reporte.", V_1L18, "UNIT_GROUND", False),
    ("CALLOUT_ACK_UNIT_04.wav", "Central recibido, nos dirigimos al sector.", V_1L18, "UNIT_GROUND", False),
    ("CALLOUT_PARTNER_JOIN_01.wav", "Dos Adam doce también en ruta, vamos en apoyo de uno Lincoln dieciocho.", V_2A12, "UNIT_GROUND", False),
    ("CALLOUT_PARTNER_JOIN_02.wav", "Aquí tres Lincoln catorce, estamos cerca del sector, nos desplazamos en apoyo.", V_3L14, "UNIT_GROUND", False),
    ("CALLOUT_PARTNER_JOIN_03.wav", "Dos Adam veintiuno disponible y en camino para cubrir el perímetro.", V_2A21, "UNIT_GROUND", False),
    ("CALLOUT_CODE4_UNIT_01.wav", "Uno Lincoln dieciocho a Central, escena controlada, Código cuatro, volvemos a patrullaje.", V_1L18, "UNIT_GROUND", False),
    ("CALLOUT_CODE4_UNIT_02.wav", "Central aquí uno Lincoln dieciocho, todo bajo control, Código cuatro y diez-ocho.", V_1L18, "UNIT_GROUND", False),
    ("CALLOUT_CODE4_UNIT_03.wav", "Escena despejada, Código cuatro, no se requieren más unidades.", V_1L18, "UNIT_GROUND", False),
    ("CALLOUT_CODE4_DISP_01.wav", "Recibido uno Lincoln dieciocho, Código cuatro registrado, todas las demás unidades anulen respuesta.", V_DISP, "DISPATCH_FULL", False),
    ("CALLOUT_CODE4_DISP_02.wav", "Diez-cuatro, incidente cerrado, queden diez-ocho disponibles.", V_DISP, "DISPATCH_FULL", False),

    # Control de tráfico + verificación inteligente de matrícula y persona (MDT)
    ("TS_UNIT_INIT_01.wav", "Uno Lincoln dieciocho a Central, iniciando control vehicular, solicito unidad de respaldo disponible.", V_1L18, "UNIT_GROUND", False),
    ("TS_UNIT_INIT_02.wav", "Central aquí uno Lincoln dieciocho, realizando parada de tráfico, mantenga canal atento.", V_1L18, "UNIT_GROUND", False),
    ("TS_UNIT_INIT_03.wav", "Uno Lincoln dieciocho en control vehicular, vehículo detenido por el margen derecho.", V_1L18, "UNIT_GROUND", False),
    ("TS_DISP_OPEN_LOC.wav", "Recibido uno Lincoln dieciocho, registrado control de tráfico en", V_DISP, "DISPATCH_OPEN", False),
    ("TS_DISP_CLOSER.wav", "manténgase atento y confirme si requiere respaldo.", V_DISP, "DISPATCH_CLOSER", False),
    ("TS_DISP_ACK_01.wav", "Recibido uno Lincoln dieciocho, registrado control de tráfico, indiquen si requieren apoyo.", V_DISP, "DISPATCH_FULL", False),
    ("TS_DISP_ACK_02.wav", "Central enterado, mantenemos tiempo en control vehicular para uno Lincoln dieciocho.", V_DISP, "DISPATCH_FULL", False),
    ("TS_APPROACH_PARTNER_01.wav", "Dos Adam doce estoy a dos cuadras por si necesitas cobertura visual en la parada.", V_2A12, "UNIT_GROUND", False),
    ("TS_APPROACH_PARTNER_02.wav", "Cuatro Adam diez disponible en la zona por si se complica el control.", V_4A10, "UNIT_GROUND", False),
    ("TS_CLEAR_UNIT_01.wav", "Uno Lincoln dieciocho a Central, control vehicular finalizado, Código cuatro.", V_1L18, "UNIT_GROUND", False),
    ("TS_CLEAR_UNIT_02.wav", "Vehículo liberado sin novedad, uno Lincoln dieciocho diez-ocho.", V_1L18, "UNIT_GROUND", False),
    ("TS_PLATE_QUERY_UNIT_01.wav", "Uno Lincoln dieciocho a Central, verifique antecedentes y vigencia de esta matrícula.", V_1L18, "UNIT_GROUND", False),
    ("TS_PLATE_QUERY_UNIT_02.wav", "Central, solicito verificación de placa y registro vehicular.", V_1L18, "UNIT_GROUND", False),
    ("TS_PLATE_RESP_DISP_01.wav", "Central recibido, placa sin reporte de robo, registro vigente, proceda con precaución.", V_DISP, "DISPATCH_FULL", False),
    ("TS_PLATE_RESP_DISP_02.wav", "Verificación lista, vehículo limpio en sistema nacional, sin órdenes activas.", V_DISP, "DISPATCH_FULL", False),
    ("TS_PLATE_RESP_DISP_03.wav", "Atención unidad, el registro presenta irregularidades administrativas, mantenga precaución.", V_DISP, "DISPATCH_FULL", False),
    ("TS_PLATE_CLEAN_OPEN.wav", "Central verificación limpia, vehículo", V_DISP, "DISPATCH_OPEN", False),
    ("TS_PLATE_CLEAN_CLOSER.wav", "sin reporte de robo y con matrícula vigente.", V_DISP, "DISPATCH_CLOSER", False),
    ("TS_PLATE_STOLEN_OPEN.wav", "Alerta prioritaria de Central, el vehículo", V_DISP, "DISPATCH_OPEN", True),
    ("TS_PLATE_STOLEN_CLOSER.wav", "arroja reporte de robo activo, trate como alto riesgo y solicite apoyo.", V_DISP, "DISPATCH_CLOSER", True),
    ("TS_PLATE_STOLEN_FULL.wav", "Alerta prioritaria de Central, el vehículo arroja reporte de robo activo, proceda con extracción de alto riesgo y solicite respaldo.", (V_DISP[0], "+10%", V_DISP[2]), "DISPATCH_ALERT", True),
    ("PED_WANTED_ALERT_01.wav", "Atención unidad, el individuo cuenta con orden de captura vigente en sistema nacional, proceda a detención diez-quince.", (V_DISP[0], "+10%", V_DISP[2]), "DISPATCH_ALERT", True),
    ("PED_WANTED_UNIT_ACK_01.wav", "Recibido Central, tenemos positivo en orden de arresto, aseguramos al sujeto.", (V_1L18[0], "+10%", V_1L18[2]), "UNIT_GROUND", True),
    ("PED_LIC_WARN_01.wav", "Central informa, la licencia de conducir aparece suspendida o vencida en el registro.", V_DISP, "DISPATCH_FULL", False),

    # Persecuciones + Telemetría en vivo + Bailout + Visual perdida + Ángel 1
    ("PUR_START_UNIT_01.wav", "Central, uno Lincoln dieciocho en persecución activa. Vehículo en fuga, solicito apoyo inmediato y prioridad de canal.", (V_1L18[0], "+12%", V_1L18[2]), "UNIT_GROUND", True),
    ("PUR_START_UNIT_02.wav", "Todas las unidades, persecución en curso. Sospechoso evadiendo alto policial, Código tres.", (V_1L18[0], "+12%", V_1L18[2]), "UNIT_GROUND", True),
    ("PUR_START_DISP_OPEN.wav", "Atención todas las unidades, Señal cien en canal táctico, persecución activa en", (V_DISP[0], "+10%", V_DISP[2]), "DISPATCH_OPEN", True),
    ("PUR_START_DISP_CLOSER.wav", "unidades cercanas converjan con precaución.", (V_DISP[0], "+10%", V_DISP[2]), "DISPATCH_CLOSER", True),
    ("PUR_START_DISP_01.wav", "Atención todas las unidades. Señal cien, persecución activa en curso, unidades cercanas respondan Código tres.", (V_DISP[0], "+10%", V_DISP[2]), "DISPATCH_ALERT", True),
    ("PUR_BACKUP_JOIN_01.wav", "Dos Adam doce entrando como unidad secundaria, mantenemos distancia de seguridad detrás de uno Lincoln dieciocho.", (V_2A12[0], "+12%", V_2A12[2]), "UNIT_GROUND", True),
    ("PUR_BACKUP_JOIN_02.wav", "Sargento catorce al habla, me integro para coordinar la persecución, reporten velocidad y rumbo.", (V_SGT[0], "+11%", V_SGT[2]), "UNIT_GROUND", True),
    ("PUR_BACKUP_JOIN_03.wav", "Cuatro Adam diez cerrando intersecciones por delante de la ruta de fuga.", (V_4A10[0], "+12%", V_4A10[2]), "UNIT_GROUND", True),
    ("PUR_BAILOUT_UNIT_01.wav", "Central, el sospechoso acaba de saltar del vehículo, iniciamos persecución a pie.", (V_1L18[0], "+13%", V_1L18[2]), "UNIT_GROUND", True),
    ("PUR_BAILOUT_DISP_OPEN.wav", "Recibido, persecución a pie activa en", (V_DISP[0], "+10%", V_DISP[2]), "DISPATCH_OPEN", True),
    ("PUR_BAILOUT_DISP_CLOSER.wav", "unidades cercanas cierren perímetro a pie.", (V_DISP[0], "+10%", V_DISP[2]), "DISPATCH_CLOSER", True),
    ("PUR_BAILOUT_BACKUP_01.wav", "Dos Adam doce en el punto, bajamos a pie por el flanco.", (V_2A12[0], "+12%", V_2A12[2]), "UNIT_GROUND", True),
    ("PUR_VISLOST_UNIT_01.wav", "Central aquí uno Lincoln dieciocho, perdimos visual momentánea del sospechoso, última dirección al frente.", (V_1L18[0], "+11%", V_1L18[2]), "UNIT_GROUND", True),
    ("PUR_VISLOST_DISP_OPEN.wav", "Atención unidades, último avistamiento", (V_DISP[0], "+10%", V_DISP[2]), "DISPATCH_OPEN", True),
    ("PUR_VISLOST_DISP_CLOSER.wav", "establezcan contención en el cuadrante.", (V_DISP[0], "+10%", V_DISP[2]), "DISPATCH_CLOSER", True),
    ("PUR_SPD_MOD_UNIT_01.wav", "Uno Lincoln dieciocho actualizando, tráfico moderado, mantenemos seguimiento estable.", (V_1L18[0], "+11%", V_1L18[2]), "UNIT_GROUND", True),
    ("PUR_SPD_HIGH_UNIT_01.wav", "Velocidad elevada superando ciento quince kilómetros por hora, conducción temeraria, precaución cruces.", (V_1L18[0], "+12%", V_1L18[2]), "UNIT_GROUND", True),
    ("PUR_SPD_EXTREME_UNIT_01.wav", "Velocidad extrema más de ciento sesenta por hora, evadiendo en sentido contrario, solicito autorización de tácticas.", (V_1L18[0], "+13%", V_1L18[2]), "UNIT_GROUND", True),
    ("PUR_TELEM_DISP_OPEN.wav", "Central actualizando persecución,", (V_DISP[0], "+10%", V_DISP[2]), "DISPATCH_OPEN", True),
    ("PUR_TELEM_DISP_CLOSER.wav", "mantengan apoyo aéreo y unidades paralelas.", (V_DISP[0], "+10%", V_DISP[2]), "DISPATCH_CLOSER", True),
    ("PUR_VISUAL_AIR_01.wav", "Ángel uno en el área, tenemos contacto visual constante desde el aire, mantengan persecución controlada.", V_AIR, "UNIT_AIR", True),
    ("PUR_VISUAL_AIR_02.wav", "Aquí Ángel uno, foco encendido sobre el objetivo, unidades en tierra pueden abrir distancia de seguridad.", V_AIR, "UNIT_AIR", True),
    ("PUR_VISUAL_AIR_03.wav", "Ángel uno reportando, el sospechoso acelera hacia el corredor principal, camino despejado al frente.", V_AIR, "UNIT_AIR", True),
    ("PUR_AIR_VEC_01.wav", "Ángel uno con reflector fijo sobre el objetivo, las intersecciones adelante se ven congestionadas.", V_AIR, "UNIT_AIR", True),
    ("PUR_AIR_VEC_02.wav", "Aquí Ángel uno, tenemos cobertura térmica completa, el sujeto intenta cambiar de ruta.", V_AIR, "UNIT_AIR", True),
    ("PUR_END_ARREST_UNIT_01.wav", "Uno Lincoln dieciocho a Central, persecución terminada, sospechoso detenido diez-quince, solicito cancelar Señal cien.", V_1L18, "UNIT_GROUND", False),
    ("PUR_END_ARREST_UNIT_02.wav", "Vehículo inmovilizado, sujeto asegurado diez-quince, Código cuatro en el punto.", V_1L18, "UNIT_GROUND", False),
    ("PUR_END_DISP_01.wav", "Central recibido, Señal cien cancelada, Código cuatro confirmado, buen trabajo unidades.", V_DISP, "DISPATCH_FULL", False),

    # 10-33 Disparos / emergencia armada
    ("GUN_1033_UNIT_01.wav", "Central, diez treinta y tres, disparos activos en nuestra posición, solicito refuerzos inmediatos Código tres.", (V_1L18[0], "+14%", V_1L18[2]), "UNIT_GROUND", True),
    ("GUN_1033_UNIT_02.wav", "Señal cien, intercambio de disparos en curso, prioridad máxima en canal.", (V_1L18[0], "+14%", V_1L18[2]), "UNIT_GROUND", True),
    ("GUN_1033_DISP_OPEN.wav", "Atención todas las unidades, diez treinta y tres, disparos reportados en", (V_DISP[0], "+10%", V_DISP[2]), "DISPATCH_OPEN", True),
    ("GUN_1033_DISP_CLOSER.wav", "respondan Código tres de inmediato, Médico doce en alerta perimetral.", (V_DISP[0], "+10%", V_DISP[2]), "DISPATCH_CLOSER", True),
    ("GUN_1033_BACKUP_01.wav", "Dos Adam doce y Sargento catorce convergiendo Código tres a toda velocidad.", (V_2A12[0], "+13%", V_2A12[2]), "UNIT_GROUND", True),

    # Arrestos
    ("ARR_UNIT_01.wav", "Uno Lincoln dieciocho a Central, tenemos al sospechoso asegurado, diez-quince bajo custodia.", V_1L18, "UNIT_GROUND", False),
    ("ARR_UNIT_02.wav", "Central aquí uno Lincoln dieciocho, detención efectuada sin bajas, iniciamos lectura de derechos.", V_1L18, "UNIT_GROUND", False),
    ("ARR_DISP_01.wav", "Recibido uno Lincoln dieciocho, diez-quince registrado, solicite transporte si lo requiere.", V_DISP, "DISPATCH_FULL", False),
    ("ARR_DISP_02.wav", "Diez-cuatro unidad, custodia anotada en sistema.", V_DISP, "DISPATCH_FULL", False),

    # Piezas CAD universales para ubicación exacta de EMS / Bomberos
    ("CAD_LOC_OPEN.wav", "Ubicación confirmada en", V_DISP, "DISPATCH_OPEN", False),
    ("CAD_LOC_CLOSER.wav", "procedan con prioridad al incidente.", V_DISP, "DISPATCH_CLOSER", False),

    # Ambulancia / EMS
    ("EMS_DISP_01.wav", "Central de emergencias a Médico doce, acuda Código tres por posible lesionado en incidente policial.", V_EMS_D, "EMS_FIRE", True),
    ("EMS_DISP_02.wav", "Despacho eme ese a Médico ocho, unidad de soporte vital requerida en escena asegurada por eme ese pe de.", V_EMS_D, "EMS_FIRE", True),
    ("EMS_ENROUTE_01.wav", "Médico doce recibido, salimos Código tres rumbo al lugar.", V_MED, "UNIT_GROUND", False),
    ("EMS_ENROUTE_02.wav", "Aquí Médico ocho, diez-cuatro, en camino con sirena.", V_4A10, "UNIT_GROUND", False),
    ("EMS_ONSCENE_01.wav", "Médico doce diez-noventa y siete en el lugar, nos acercamos al paciente con el equipo.", V_MED, "UNIT_GROUND", False),
    ("EMS_ONSCENE_02.wav", "Médico ocho en escena, policías, el área ya está segura para atención médica.", V_4A10, "UNIT_GROUND", False),
    ("EMS_COORD_COP_01.wav", "Uno Lincoln dieciocho a Médico, perímetro asegurado, pueden trabajar con tranquilidad.", V_1L18, "UNIT_GROUND", False),
    ("EMS_COORD_MEDIC_01.wav", "Oficial, signos vitales estabilizados, preparamos traslado al centro hospitalario más cercano.", V_MED, "UNIT_GROUND", False),
    ("EMS_COORD_MEDIC_02.wav", "Compañeros de eme ese pe de, paciente asegurado en camilla, quedamos disponibles tras la entrega en urgencias.", V_4A10, "UNIT_GROUND", False),
    ("EMS_DOA_01.wav", "Médico doce en el lugar, paciente sin signos vitales ni respuesta, declaramos deceso y solicitamos Medicina Forense.", V_MED, "UNIT_GROUND", False),
    ("EMS_DOA_DISP_01.wav", "Recibido Médico doce, despachamos Forense al punto, unidades policiales resguarden la escena.", V_DISP, "DISPATCH_FULL", False),

    # Bomberos / Fire Department
    ("FIRE_PROACTIVE_01.wav", "Uno Lincoln dieciocho a Central, foco de incendio activo en escena, despache Bomberos Código tres.", (V_1L18[0], "+11%", V_1L18[2]), "UNIT_GROUND", True),
    ("FIRE_REQ_UNIT_01.wav", "Uno Lincoln dieciocho a Central, solicitamos unidad de Bomberos en el punto, riesgo de incendio activo.", (V_1L18[0], "+11%", V_1L18[2]), "UNIT_GROUND", True),
    ("FIRE_REQ_UNIT_02.wav", "Central, necesitamos máquina de Bomberos Código tres para aseguramiento y rescate vehicular.", (V_1L18[0], "+11%", V_1L18[2]), "UNIT_GROUND", True),
    ("FIRE_DISP_01.wav", "Central de Bomberos a Máquina siete, alarma activa, acuda Código tres a solicitud policial.", V_FIR_D, "EMS_FIRE", True),
    ("FIRE_DISP_02.wav", "Despacho Bomberos a Camión tres, respuesta de emergencia para control de fuego y rescate.", V_FIR_D, "EMS_FIRE", True),
    ("FIRE_ENROUTE_01.wav", "Máquina siete enterada, salimos de estación Código tres hacia el incidente.", V_CAP, "UNIT_GROUND", False),
    ("FIRE_ENROUTE_02.wav", "Camión tres en camino con línea de ataque preparada, tiempo estimado dos minutos.", V_2A21, "UNIT_GROUND", False),
    ("FIRE_ONSCENE_01.wav", "Máquina siete diez-noventa y siete en el lugar, desplegando mangueras; policía, mantengan el tráfico bloqueado.", V_CAP, "UNIT_GROUND", False),
    ("FIRE_ONSCENE_02.wav", "Camión tres en escena, verificando materiales inflamables y estabilizando el vehículo.", V_2A21, "UNIT_GROUND", False),
    ("FIRE_COORD_COP_01.wav", "Uno Lincoln dieciocho recibido Bomberos, mantenemos perímetro cerrado y calle despejada mientras trabajan.", V_1L18, "UNIT_GROUND", False),
    ("FIRE_COORD_CLEAR_01.wav", "Máquina siete a Central y LSPD, foco extinguido y zona enfriada, sin riesgo adicional, entregamos la escena a policía.", V_CAP, "UNIT_GROUND", False),

    # 14 conversaciones espontáneas policía-policía y policía-Central en patrulla 10-8
    ("AMB_01_A.wav", "Dos Adam doce a Central, tránsito denso sobre Bulevar Váinwud, sin novedad de momento.", V_2A12, "UNIT_GROUND", False),
    ("AMB_01_B.wav", "Recibido dos Adam doce, continúe vigilancia preventiva en el corredor.", V_DISP, "DISPATCH_FULL", False),
    ("AMB_02_A.wav", "Motor cuatro a tres Lincoln catorce, tengo radar montado cerca de Del Perro, el flujo circula sobre el límite.", V_MTR4, "UNIT_GROUND", False),
    ("AMB_02_B.wav", "Copiado Motor cuatro, voy pasando tu cuadrante en cinco minutos si necesitas apoyo con interceptación.", V_3L14, "UNIT_GROUND", False),
    ("AMB_03_A.wav", "Ángel uno a todas las unidades en tierra, cielo despejado sobre la zona sur, apoyo aéreo diez-ocho disponible.", V_AIR, "UNIT_AIR", False),
    ("AMB_03_B.wav", "Gracias Ángel uno, Sargento catorce enterado, te avisamos si salta alguna persecución.", V_SGT, "UNIT_GROUND", False),
    ("AMB_04_A.wav", "Central aquí cuatro Adam diez, pásame un momento diez-siete para cargar combustible en La Mesa.", V_4A10, "UNIT_GROUND", False),
    ("AMB_04_B.wav", "Diez-cuatro cuatro Adam diez, anotado fuera de servicio temporal por abastecimiento.", V_DISP, "DISPATCH_FULL", False),
    ("AMB_05_A.wav", "Dos Adam veintiuno para dos Adam doce, todo tranquilo por tu sector.", V_2A21, "UNIT_GROUND", False),
    ("AMB_05_B.wav", "Todo bajo control por acá, solo un par de infracciones menores, mantente alerta.", V_2A12, "UNIT_GROUND", False),
    ("AMB_06_A.wav", "Central a todas las unidades, mantengan precaución al norte de Sándi Shors por reporte previo de conducción temeraria.", V_DISP, "DISPATCH_FULL", False),
    ("AMB_06_B.wav", "Tres Lincoln veintidós recibido Central, patrullamos la ruta ahora mismo.", V_3L14, "UNIT_GROUND", False),
    ("AMB_07_A.wav", "Sargento catorce a Central, revisión de turno completa, todas las patrullas operativas en frecuencia.", V_SGT, "UNIT_GROUND", False),
    ("AMB_07_B.wav", "Recibido Sargento, agradecido, seguimos monitoreando la frecuencia principal.", V_DISP, "DISPATCH_FULL", False),
    ("AMB_08_A.wav", "Central a todas las unidades en sector sur: alerta BOLO por sedán oscuro sin placas visto cerca de Déivis.", V_DISP, "DISPATCH_FULL", False),
    ("AMB_08_B.wav", "Dos Adam doce copiado el boletín, mantenemos barrido visual en el cuadrante.", V_2A12, "UNIT_GROUND", False),
    ("AMB_09_A.wav", "Unidad canina cinco diez-ocho saliendo de estación Míshon Rou, disponible para búsquedas y narcóticos.", V_K9, "UNIT_GROUND", False),
    ("AMB_09_B.wav", "Recibido unidad cinco, registrado disponible en el distrito centro.", V_DISP, "DISPATCH_FULL", False),
    ("AMB_10_A.wav", "Sargento catorce informando, equipo táctico SWAT en espera preventiva en estación, avisen ante sujeto atrincherado.", V_SGT, "UNIT_GROUND", False),
    ("AMB_10_B.wav", "Tres Lincoln catorce enterado Sargento, buen saber que siguen listos en frecuencia.", V_3L14, "UNIT_GROUND", False),
    ("AMB_11_A.wav", "Dos Adam veintiuno a Motor cuatro, la grúa municipal ya retiró el vehículo averiado del Bulevar Olímpic.", V_2A21, "UNIT_GROUND", False),
    ("AMB_11_B.wav", "Excelente, gracias por confirmar, ya se agiliza el carril rápido.", V_MTR4, "UNIT_GROUND", False),
    ("AMB_12_A.wav", "Médico doce a Central eme ese, regresamos diez-ocho tras entrega estable en hospital Pílbox.", V_MED, "UNIT_GROUND", False),
    ("AMB_12_B.wav", "Diez-cuatro Médico doce, quedan nuevamente en servicio en zona metropolitana.", V_EMS_D, "EMS_FIRE", False),
    ("AMB_13_A.wav", "Tres Lincoln catorce por carretera de Gran Océano, visibilidad despejada hacia Chúmash.", V_3L14, "UNIT_GROUND", False),
    ("AMB_13_B.wav", "Recibido tres Lincoln catorce, continúe recorrido preventivo hacia el norte.", V_DISP, "DISPATCH_FULL", False),
    ("AMB_14_A.wav", "Cuatro Adam diez a dos Adam doce, nos vemos diez-siete para café rápido en Vespúchi.", V_4A10, "UNIT_GROUND", False),
    ("AMB_14_B.wav", "Negativo por ahora compañero, acabo de ver un vehículo sospechoso circulando sin luces.", V_2A12, "UNIT_GROUND", False),

    # 8 conversaciones adicionales (22 en total)
    ("AMB_15_A.wav", "Central a todas las unidades, recuerden identificarse con indicativo completo y código de respuesta en cada transmisión.", V_DISP, "DISPATCH_FULL", False),
    ("AMB_15_B.wav", "Tres Lincoln catorce copiado, identificaciones completas y canal despejado.", V_3L14, "UNIT_GROUND", False),
    ("AMB_16_A.wav", "Sargento catorce a todas las unidades, antes de bajar del vehículo revisen chaleco, linterna y radio portátil.", V_SGT, "UNIT_GROUND", False),
    ("AMB_16_B.wav", "Dos Adam veintiuno copiado, equipo completo y prueba de radio cinco por cinco.", V_2A21, "UNIT_GROUND", False),
    ("AMB_17_A.wav", "Cuatro Adam diez a dos Adam doce, si realizas un control en el sector te cubro desde la cuadra siguiente.", V_4A10, "UNIT_GROUND", False),
    ("AMB_17_B.wav", "Copiado cuatro Adam diez, te aviso por el canal antes de iniciar la parada.", V_2A12, "UNIT_GROUND", False),
    ("AMB_18_A.wav", "Central, tres Lincoln catorce, terminando el informe del último servicio antes de volver a patrullar.", V_3L14, "UNIT_GROUND", False),
    ("AMB_18_B.wav", "Recibido tres Lincoln catorce, sin prisa, avise cuando quede nuevamente diez-ocho.", V_DISP, "DISPATCH_FULL", False),
    ("AMB_19_A.wav", "Motor cuatro a Central, tráfico bastante cargado en el corredor, recomiendo paciencia y luces de emergencia si hay servicio.", V_MTR4, "UNIT_GROUND", False),
    ("AMB_19_B.wav", "Recibido Motor cuatro, anotado flujo denso, unidades eviten maniobras bruscas.", V_DISP, "DISPATCH_FULL", False),
    ("AMB_20_A.wav", "Dos Adam doce, está lloviendo fuerte en el sector, visibilidad reducida sobre la calzada.", V_2A12, "UNIT_GROUND", False),
    ("AMB_20_B.wav", "Recibido, precaución en calzadas mojadas, reduzcan velocidad en autopista.", V_DISP, "DISPATCH_FULL", False),
    ("AMB_21_A.wav", "Sargento catorce, turno nocturno tranquilo por ahora, mantengan luces y vigilancia en callejones.", V_SGT, "UNIT_GROUND", False),
    ("AMB_21_B.wav", "Cuatro Adam diez copiado, patrullando con linterna y atención en comercios cerrados.", V_4A10, "UNIT_GROUND", False),
    ("AMB_22_A.wav", "Sargento catorce, recuerden cerrar el perímetro antes de acercarse a un vehículo sospechoso.", V_SGT, "UNIT_GROUND", False),
    ("AMB_22_B.wav", "Dos Adam veintiuno copiado, aproximación por el lado del copiloto y cobertura cruzada.", V_2A21, "UNIT_GROUND", False),
]


async def synth_one(sem, texto, voz, destino):
    async with sem:
        for att in range(4):
            try:
                comm = edge_tts.Communicate(texto, voz[0], rate=voz[1], pitch=voz[2])
                await comm.save(destino)
                if os.path.exists(destino) and os.path.getsize(destino) > 500:
                    return None
                raise RuntimeError("mp3 vacío")
            except Exception as e:
                if att == 3:
                    return f"{destino}: {e}"
                await asyncio.sleep(1.0 + att)


async def synth_all(tasks):
    sem = asyncio.Semaphore(10)
    res = await asyncio.gather(*[synth_one(sem, *t) for t in tasks])
    return [r for r in res if r]


def selected_clips(argv):
    """Permite regenerar solo los clips indicados: --stems AMB_15,AMB_16"""
    if "--stems" not in argv:
        return CLIPS
    idx = argv.index("--stems")
    if idx + 1 >= len(argv):
        raise SystemExit("--stems requiere una lista separada por comas")
    wanted = [s.strip().upper() for s in argv[idx + 1].split(",") if s.strip()]
    clips = [c for c in CLIPS if any(c[0].upper().startswith(s) for s in wanted)]
    if not clips:
        raise SystemExit("Ningún clip coincide con --stems")
    return clips


def main():
    clips = selected_clips(sys.argv[1:])
    os.makedirs(OUT_DIR, exist_ok=True)
    tmp = tempfile.mkdtemp(prefix="tactica_v2_")
    tasks = []
    mp3s = []
    for fname, texto, voz, _perfil, _st in clips:
        mp3 = os.path.join(tmp, fname + ".mp3")
        mp3s.append(mp3)
        tasks.append((texto, voz, mp3))

    print(f"Sintetizando {len(tasks)} clips v2.0 de ComunicacionTacticaES...", flush=True)
    errs = asyncio.run(synth_all(tasks))
    if errs:
        raise RuntimeError(f"Errores Edge TTS: {errs[:5]}")

    ok = 0
    for (fname, _txt, _voz, perfil, estres), mp3 in zip(clips, mp3s):
        d = miniaudio.decode_file(mp3, output_format=miniaudio.SampleFormat.SIGNED16, nchannels=1)
        arr = np.frombuffer(d.samples, dtype="<i2").astype(np.float64)
        dest = os.path.join(OUT_DIR, fname)
        lead_s = 0.009 if perfil in ("DISPATCH_OPEN", "DISPATCH_CLOSER") else 0.015
        tail_s = 0.010 if perfil in ("DISPATCH_OPEN", "DISPATCH_CLOSER") else 0.022
        if DSP.procesar_y_escribir(arr, d.sample_rate, 24000, 1, dest, perfil, fname, lead_s, tail_s, estres):
            ok += 1
        else:
            raise RuntimeError(f"Fallo DSP en {fname}")

    shutil.rmtree(tmp, ignore_errors=True)
    print(f"Completado ComunicacionTacticaES Audio v2.0: {ok}/{len(clips)} WAVs en {OUT_DIR}")


if __name__ == "__main__":
    main()
