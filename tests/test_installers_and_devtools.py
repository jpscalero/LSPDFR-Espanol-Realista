# -*- coding: utf-8 -*-
import json
import os
import tomllib
import unittest

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), ".."))


class TestInstallersAndDevTools(unittest.TestCase):
    def test_installer_and_uninstaller_scripts_present(self):
        for rel in (
            "installers/Instalar-Facil.bat",
            "installers/Instalar-LSPDFR-Espanol-Realista.ps1",
            "installers/Desinstalar-Facil.bat",
            "installers/Desinstalar-y-Restaurar.ps1",
            "tools/doctor.ps1",
            "dev.ps1",
        ):
            p = os.path.join(ROOT, rel)
            self.assertTrue(os.path.isfile(p), f"Falta archivo: {rel}")

        with open(os.path.join(ROOT, "installers", "Instalar-LSPDFR-Espanol-Realista.ps1"), encoding="utf-8") as fh:
            inst = fh.read()
        self.assertIn("SHA256", inst)
        self.assertIn("_backup_pre_lspdfr_es_", inst)
        self.assertIn("Get-Process -Name 'GTA5'", inst)

        with open(os.path.join(ROOT, "installers", "Desinstalar-y-Restaurar.ps1"), encoding="utf-8") as fh:
            uninst = fh.read()
        self.assertIn("_backup_pre_lspdfr_es_*", uninst)
        self.assertIn(".before-es", uninst)

    def test_pyproject_and_vscode_configs_valid(self):
        pp = os.path.join(ROOT, "pyproject.toml")
        with open(pp, "rb") as fh:
            data = tomllib.load(fh)
        self.assertEqual(data["project"]["name"], "lspdfr-espanol-realista-tools")
        self.assertIn("numpy>=1.24.0", data["project"]["dependencies"])

        for rel in (".vscode/extensions.json", ".vscode/settings.json", ".vscode/tasks.json"):
            with open(os.path.join(ROOT, rel), encoding="utf-8") as fh:
                parsed = json.load(fh)
            self.assertIsInstance(parsed, dict)


if __name__ == "__main__":
    unittest.main()
