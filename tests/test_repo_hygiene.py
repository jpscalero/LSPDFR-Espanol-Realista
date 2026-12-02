# -*- coding: utf-8 -*-
import os
import re
import unittest
import xml.etree.ElementTree as ET

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), ".."))


class TestRepoHygieneAndIntegrity(unittest.TestCase):
    def test_zero_secrets_zero_personal_paths_and_valid_xml(self):
        secret_re = re.compile(r'(AIza[0-9A-Za-z_-]{20,}|gsk_[0-9A-Za-z]{20,}|ghp_[0-9A-Za-z]{20,}|AQ\.Ab[0-9A-Za-z_-]{15,})')
        user_re = re.compile(r'[A-Za-z]:[/\\]Users[/\\](?!TuUsuario|YourUser|Public|Default|<)[A-Za-z0-9._-]+', re.I)
        local_ref_re = re.compile('(' + '|'.join(['LSPDFR_Radio_' + 'ES_2026', 'file:/' + '//', 'freebuff' + '-desktop']) + ')', re.I)

        xml_parsed = 0
        scanned = 0
        for root, _, files in os.walk(ROOT):
            parts = root.split(os.sep)
            if '.git' in parts or 'dist' in parts or '__pycache__' in parts:
                continue
            for fn in files:
                p = os.path.join(root, fn)
                if fn.endswith(('.xml', '.csproj')):
                    ET.parse(p)
                    xml_parsed += 1
                if not fn.endswith(('.py', '.cs', '.md', '.ini', '.ps1', '.bat', '.yml', '.yaml', '.csproj', '.txt', '.toml', '.json')):
                    continue
                scanned += 1
                with open(p, encoding='utf-8', errors='ignore') as fh:
                    txt = fh.read()
                self.assertIsNone(secret_re.search(txt), f'Secreto detectado en {p}')
                self.assertIsNone(user_re.search(txt), f'Ruta de usuario detectada en {p}')
                self.assertIsNone(local_ref_re.search(txt), f'Referencia local detectada en {p}')

        self.assertGreaterEqual(xml_parsed, 1)
        self.assertGreaterEqual(scanned, 45)

    def test_required_governance_and_doc_files_exist(self):
        required = [
            "README.md",
            "ARCHITECTURE.md",
            "CHANGELOG.md",
            "CONTRIBUTING.md",
            "CODE_OF_CONDUCT.md",
            "SECURITY.md",
            "SUPPORT.md",
            "LICENSE",
            "pyproject.toml",
            "dev.ps1",
            ".gitignore",
            ".gitattributes",
            ".editorconfig",
            ".vscode/extensions.json",
            ".vscode/settings.json",
            ".vscode/tasks.json",
            ".github/workflows/ci-audit.yml",
            ".github/dependabot.yml",
            ".github/ISSUE_TEMPLATE/config.yml",
            "docs/ROADMAP.md",
            "docs/INFORME_TECNICO_v0.2.0.md",
            "docs/AUDITORIA_Y_CORRECCIONES_v0.2.1.md",
            "docs/GLOSARIO_CODIGOS_LSPD.md",
            "docs/TABLA_FONETICA_ES.md",
            "installers/Instalar-Facil.bat",
            "installers/Instalar-LSPDFR-Espanol-Realista.ps1",
            "installers/Desinstalar-Facil.bat",
            "installers/Desinstalar-y-Restaurar.ps1",
            "tools/doctor.ps1",
            "tests/csharp/run_csharp_tests.ps1",
            "tests/csharp/test_powershell_and_installer_e2e.ps1",
            "tools/qa/run_all_checks.ps1",
        ]
        for rel in required:
            p = os.path.join(ROOT, rel)
            self.assertTrue(os.path.isfile(p), f"Falta archivo obligatorio del repositorio: {rel}")

    def test_markdown_relative_links_resolve(self):
        for md_rel in (
            "README.md",
            "ARCHITECTURE.md",
            "CHANGELOG.md",
            "CONTRIBUTING.md",
            "SECURITY.md",
            "SUPPORT.md",
            "docs/ROADMAP.md",
            "docs/INFORME_TECNICO_v0.2.0.md",
            "docs/AUDITORIA_Y_CORRECCIONES_v0.2.1.md",
            "docs/GLOSARIO_CODIGOS_LSPD.md",
        ):
            p = os.path.join(ROOT, md_rel)
            base_dir = os.path.dirname(p)
            with open(p, encoding="utf-8") as fh:
                txt = fh.read()
            for target in re.findall(r'\]\(([^)#\s]+)(?:#[^)]*)?\)', txt):
                if target.startswith(("http://", "https://", "mailto:")):
                    continue
                resolved = os.path.abspath(os.path.join(base_dir, target))
                self.assertTrue(os.path.exists(resolved), f"Enlace relativo roto en {md_rel}: {target}")


if __name__ == "__main__":
    unittest.main()
