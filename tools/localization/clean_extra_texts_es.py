# -*- coding: utf-8 -*-
"""Paso extra: limpia restos de inglés y modismos en:
- ChillLSCallouts/Languages/DeadBodyFound/DeadBodyFound_es.xml y ChillLS_Callouts_es.xml
- StopThePed/TrafficStopQuestions.xml
- CompuLite/Charges.xml y Citations.xml
- PolicingRedefined/Backup/CustomUnitNames.xml
"""
import os
import shutil
import xml.etree.ElementTree as ET

GTA = os.environ.get("GTAV_DIR", r"C:\Program Files (x86)\Steam\steamapps\common\Grand Theft Auto V")
LSPDFR = os.path.join(GTA, "plugins", "LSPDFR")


def backup_once(path):
    bak = path + ".before-es"
    if not os.path.exists(bak):
        shutil.copy2(path, bak)


def apply_replacements(rel, pairs):
    p = os.path.join(LSPDFR, rel)
    backup_once(p)
    with open(p, "rb") as fh:
        raw = fh.read()
    has_bom = raw.startswith(b"\xef\xbb\xbf")
    s = raw.decode("utf-8-sig" if has_bom else "utf-8")
    n = 0
    for a, b in pairs:
        if a in s:
            s = s.replace(a, b)
            n += 1
    ET.fromstring(s.encode("utf-8"))
    with open(p, "wb") as fh:
        if has_bom:
            fh.write(b"\xef\xbb\xbf")
        fh.write(s.encode("utf-8"))
    print(f"[OK] {rel}: {n} reemplazos aplicados y XML validado")


def main():
    # 1. DeadBodyFound_es.xml
    apply_replacements(
        r"ChillLSCallouts\Languages\DeadBodyFound\DeadBodyFound_es.xml",
        [
            ("Document everything carefully and bring anything relevant back to me. I'll get a fuller statement from the resident.",
             "Documenta todo con cuidado y tráeme cualquier pista relevante. Yo tomaré una declaración más completa al residente."),
            (">Belladonna residence<", ">Residencia Belladonna<"),
            (">Security guard<", ">Guardia de seguridad<"),
            (">Maid<", ">Empleada doméstica<"),
            (">Arrest Salvatore Belladonna<", ">Arrestar a Salvatore Belladonna<"),
            (">Security Guard<", ">Guardia de Seguridad<"),
            ("Press ~b~{0}~w~ to speak with Belladonna's security guard.",
             "Pulsa ~b~{0}~w~ para hablar con el guardia de seguridad de Belladonna."),
            ("Press ~b~{0}~w~ to question Salvatore Belladonna.",
             "Pulsa ~b~{0}~w~ para interrogar a Salvatore Belladonna."),
            ("Press ~b~{0}~w~ to hear what the maid knows.",
             "Pulsa ~b~{0}~w~ para escuchar lo que sabe la empleada."),
            ("Take ~r~Salvatore Belladonna~w~ into custody.",
             "Detén y pon bajo custodia a ~r~Salvatore Belladonna~w~."),
            ("The final assignment was at the residence of Salvatore Belladonna. Belladonna is known for wanting to look his enemies in the eye and has been linked to numerous drug deals, although investigators have never been able to prove the allegations.",
             "El último servicio fue en la residencia de Salvatore Belladonna. Es conocido por querer mirar a sus enemigos a los ojos y se le ha vinculado con varios tratos de droga, aunque los investigadores nunca lograron probarlo."),
            ("There is currently insufficient evidence to detain Belladonna. Leave the property and continue the investigation.",
             "Por ahora no hay pruebas suficientes para detener a Belladonna. Sal de la propiedad y continúa la investigación."),
            ("The maid's statement establishes probable cause. A provisional arrest warrant has been authorized for Salvatore Belladonna. Return to the residence and take him into custody.",
             "La declaración de la empleada establece causa probable. Se autorizó una orden de arresto provisional contra Salvatore Belladonna. Regresa a la residencia y ponlo bajo custodia."),
            ("~y~The maid is waiting outside to speak privately.~w~ Meet her at the marked position.",
             "~y~La empleada espera afuera para hablar en privado.~w~ Reúnete con ella en el punto marcado."),
            ("~r~Belladonna is dead.~w~ The primary arrest target was not taken alive.",
             "~r~Belladonna murió.~w~ El objetivo principal de captura no fue detenido con vida."),
            ("~g~Salvatore Belladonna is in custody.~w~ The homicide investigation can be concluded.",
             "~g~Salvatore Belladonna está bajo custodia.~w~ La investigación por homicidio puede concluirse."),
            ("~b~Belladonna is surrendering.~w~ Move in and complete the arrest.",
             "~b~Belladonna se está rindiendo.~w~ Acércate y completa el arresto."),
            ("I need to speak with Salvatore Belladonna about a former security guard who worked here.",
             "Necesito hablar con Salvatore Belladonna sobre un exguardia de seguridad que trabajó aquí."),
            ("Mr. Belladonna is available. He is behind the house. Keep this conversation respectful.",
             "El señor Belladonna está disponible. Se encuentra detrás de la casa. Mantenga esta conversación con respeto."),
            ("One of your former security guards, {victim}, was found murdered this morning. He worked at this property shortly before his death.",
             "Uno de sus exguardias de seguridad, {victim}, fue hallado asesinado esta mañana. Trabajó en esta propiedad poco antes de morir."),
            ("A terrible story, officer. Employees come and go. Their private troubles are not my responsibility.",
             "Qué historia tan terrible, agente. Los empleados vienen y van. Sus problemas privados no son responsabilidad mía."),
            ("He told his manager he witnessed something unusual during a shift here.",
             "Le dijo a su gerente que presenció algo inusual durante un turno aquí."),
            ("Then you should investigate something unusual. You did not come here with evidence against me.",
             "Entonces deberían investigar algo inusual. No vinieron aquí con pruebas en mi contra."),
            ("You know where the gate is. Come back when suspicion has become proof.",
             "Ya conoce dónde está la salida. Regrese cuando la sospecha se convierta en prueba."),
            ("Officer, I have to tell you something.",
             "Agente, tengo que contarle algo."),
            ("Tell me exactly what you know.",
             "Dígame exactamente lo que sabe."),
            ("I heard Mr. Belladonna arrange for someone to deal with the guard, but then he decided to do it himself.",
             "Escuché al señor Belladonna coordinar que alguien se encargara del guardia, pero luego decidió hacerlo él mismo."),
            ("He came home early this morning. He had not slept here, and he was angry and covered in dirt.",
             "Llegó a casa de madrugada. No había pasado la noche aquí, venía furioso y cubierto de tierra."),
            ("Why did he target {victim}?",
             "¿Por qué atacó a {victim}?"),
            ("The guard witnessed a drug deal inside this house. Mr. Belladonna said he could not be trusted and that he wanted to look him in the eye.",
             "El guardia presenció un trato de drogas dentro de esta casa. El señor Belladonna dijo que no era de fiar y que quería mirarlo a los ojos."),
            ("I was afraid to say anything while his security men could hear me.",
             "Tenía miedo de decir algo mientras sus hombres de seguridad podían escucharme."),
        ],
    )

    # 2. StopThePed TrafficStopQuestions.xml
    apply_replacements(
        r"StopThePed\TrafficStopQuestions.xml",
        [
            ("<Answer>¡Nope!</Answer>", "<Answer>¡Para nada!</Answer>"),
            ("<Answer>Tengo el derecho de callar el infierno...</Answer>", "<Answer>¡Tengo derecho a guardar silencio!</Answer>"),
            ("<Answer>Tengo el derecho de callarme la maldita boca...</Answer>", "<Answer>¡Tengo derecho a no declarar nada!</Answer>"),
            ("<Answer>Me siento elevado ahora...</Answer>", "<Answer>Ando bastante alterado ahora...</Answer>"),
            ("<Answer>Sin dinero.. sin drogas..</Answer>", "<Answer>No traigo dinero ni drogas.</Answer>"),
            ("<Answer>¡Del infierno!</Answer>", "<Answer>¡De bastante lejos!</Answer>"),
        ],
    )

    # 3. CompuLite Charges & Citations -> licencia neutra
    apply_replacements(
        r"CompuLite\Charges.xml",
        [
            ("Conducir con el carné suspendido", "Conducir con la licencia suspendida"),
            ("Conducir con el carné retirado", "Conducir con la licencia revocada"),
            ("Posesión de carné de conducir o identificación falsos", "Posesión de licencia de conducir o identificación falsa"),
            ("Posesión de carné de conducir o identificación robados", "Posesión de licencia de conducir o identificación robada"),
        ],
    )
    apply_replacements(
        r"CompuLite\Citations.xml",
        [
            ("Conducir con el carné suspendido", "Conducir con la licencia suspendida"),
            ("Conducir con el carné retirado", "Conducir con la licencia revocada"),
            ("Conducir sin carné", "Conducir sin licencia"),
            ("Carné de conducir caducado (&gt;30 días)", "Licencia de conducir vencida (más de 30 días)"),
            ("Carné de conducir caducado", "Licencia de conducir vencida"),
            ('name="Gamberrismo"', 'name="Vandalismo y desorden público"'),
        ],
    )

    # 4. PolicingRedefined CustomUnitNames.xml
    apply_replacements(
        r"PolicingRedefined\Backup\CustomUnitNames.xml",
        [
            (
                '    <CustomNameList id="lspd">\n        <Name>ADAM-14</Name>\n    </CustomNameList>',
                '    <CustomNameList id="lspd">\n        <Name>1-ADAM-12</Name>\n        <Name>1-ADAM-14</Name>\n        <Name>2-ADAM-12</Name>\n        <Name>2-ADAM-21</Name>\n        <Name>3-LINCOLN-14</Name>\n        <Name>4-ADAM-10</Name>\n        <Name>4-LINCOLN-18</Name>\n    </CustomNameList>',
            ),
            (
                '    <CustomNameList id="lspd">\r\n        <Name>ADAM-14</Name>\r\n    </CustomNameList>',
                '    <CustomNameList id="lspd">\r\n        <Name>1-ADAM-12</Name>\r\n        <Name>1-ADAM-14</Name>\r\n        <Name>2-ADAM-12</Name>\r\n        <Name>2-ADAM-21</Name>\r\n        <Name>3-LINCOLN-14</Name>\r\n        <Name>4-ADAM-10</Name>\r\n        <Name>4-LINCOLN-18</Name>\r\n    </CustomNameList>',
            ),
        ],
    )


if __name__ == "__main__":
    main()
