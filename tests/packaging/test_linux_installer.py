"""Offline installer checks; all writes stay inside a temporary directory."""
import hashlib
import os
from pathlib import Path
import subprocess
import tempfile
import unittest


INSTALLER = Path(__file__).resolve().parents[2] / 'packaging/linux/install.sh'
APPIMAGE = b'''#!/bin/sh
if [ "${1:-}" = --appimage-extract ]; then
    mkdir -p squashfs-root
    printf icon > "squashfs-root/$2"
else
    printf '%s\\n' "$@"
fi
'''


class InstallerChecks(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory(prefix='studio install ')
        self.addCleanup(self.temp.cleanup)
        self.root = Path(self.temp.name)
        self.home = self.root / ("home ' $ ` % " + chr(92) + ' "')
        self.home.mkdir()
        self.bin = self.root / 'tools'
        self.bin.mkdir()
        self.asset = self.root / 'fixture.AppImage'
        self.asset.write_bytes(APPIMAGE)
        self.checksums = self.root / 'checksums'
        digest = hashlib.sha256(APPIMAGE).hexdigest()
        self.checksums.write_text(f'{digest}  KanataStudio-0.2.1-x86_64.AppImage\n')
        self.env = dict(os.environ, HOME=str(self.home), XDG_DATA_HOME=str(self.home / 'data'),
                        PATH=f'{self.bin}:/usr/bin:/bin', FIXTURE=str(self.asset),
                        CHECKSUMS=str(self.checksums), MACHINE='x86_64')
        self.tool('uname', '''#!/bin/sh
case $1 in -s) echo Linux ;; -m) echo "$MACHINE" ;; esac
''')
        self.tool('curl', '''#!/bin/sh
while [ "$#" -gt 1 ]; do
    case $1 in --output) output=$2; shift 2 ;; *) shift ;; esac
done
case $1 in
    */latest) printf https://github.com/helldio/kanata-studio/releases/tag/v0.2.1 ;;
    */Linux-SHA256SUMS.txt) cp "$CHECKSUMS" "$output" ;;
    */KanataStudio-0.2.1-x86_64.AppImage) cp "$FIXTURE" "$output" ;;
    *) exit 22 ;;
esac
''')

    def tool(self, name, text):
        path = self.bin / name
        path.write_text(text)
        path.chmod(0o755)

    def run_installer(self, *args):
        # Feed stdin exactly as curl | sh does.
        return subprocess.run(['sh', '-s', '--', *args], input=INSTALLER.read_text(),
                              text=True, capture_output=True, env=self.env)

    @property
    def installed(self):
        return Path(self.env['XDG_DATA_HOME']) / 'kanata-studio/KanataStudio.AppImage'

    def test_latest_install_and_launcher_arguments(self):
        result = self.run_installer()
        self.assertEqual(result.returncode, 0, result.stdout + result.stderr)
        self.assertEqual(self.installed.read_bytes(), APPIMAGE)
        launcher = self.home / '.local/bin/kanata-studio'
        launch = subprocess.run([str(launcher), 'profile with spaces.kbd', '$literal'],
                                text=True, capture_output=True)
        self.assertEqual(launch.returncode, 0, launch.stderr)
        self.assertEqual(launch.stdout, 'profile with spaces.kbd\n$literal\n')
        desktop = Path(self.env['XDG_DATA_HOME']) / 'applications/io.github.helldio.KanataStudio.desktop'
        self.assertIn('Name=Kanata Studio', desktop.read_text())
        if subprocess.run(['sh', '-c', 'command -v desktop-file-validate'],
                          capture_output=True).returncode == 0:
            validation = subprocess.run(['desktop-file-validate', str(desktop)],
                                        text=True, capture_output=True)
            self.assertEqual(validation.returncode, 0, validation.stdout + validation.stderr)

    def test_pinned_version_and_upgrade(self):
        self.assertEqual(self.run_installer('--version', 'v0.2.1').returncode, 0)
        self.assertEqual(self.run_installer('--version', '0.2.1').returncode, 0)

    def test_checksum_failure_preserves_installation(self):
        self.assertEqual(self.run_installer().returncode, 0)
        self.checksums.write_text('0' * 64 + '  KanataStudio-0.2.1-x86_64.AppImage\n')
        result = self.run_installer()
        self.assertNotEqual(result.returncode, 0)
        self.assertIn('checksum verification failed', result.stderr)
        self.assertEqual(self.installed.read_bytes(), APPIMAGE)

    def test_missing_checksum(self):
        self.checksums.write_text('')
        self.assertNotEqual(self.run_installer().returncode, 0)
        self.assertFalse(self.installed.exists())

    def test_unpublished_architecture(self):
        self.env['MACHINE'] = 'aarch64'
        result = self.run_installer()
        self.assertNotEqual(result.returncode, 0)
        self.assertIn('release provides this architecture', result.stderr)
        self.assertFalse(self.installed.exists())

    def test_unsupported_architecture(self):
        self.env['MACHINE'] = 'riscv64'
        self.assertNotEqual(self.run_installer().returncode, 0)

    def test_invalid_arguments(self):
        for args in [('--version',), ('--version', '../bad'), ('--unknown',)]:
            with self.subTest(args=args):
                self.assertNotEqual(self.run_installer(*args).returncode, 0)
        self.assertFalse(self.installed.exists())

    def test_relative_xdg_path_uses_default(self):
        self.env['XDG_DATA_HOME'] = 'relative'
        result = self.run_installer()
        self.assertEqual(result.returncode, 0, result.stderr)
        self.assertTrue((self.home / '.local/share/kanata-studio/KanataStudio.AppImage').exists())


if __name__ == '__main__':
    unittest.main()
