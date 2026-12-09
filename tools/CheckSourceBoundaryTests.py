import unittest
import importlib.util
from pathlib import Path

spec = importlib.util.spec_from_file_location("source_boundary", Path(__file__).with_name("Check-SourceBoundary.py"))
policy = importlib.util.module_from_spec(spec)
spec.loader.exec_module(policy)


class SourceBoundaryTests(unittest.TestCase):
    def test_build_outputs_and_private_files_are_rejected(self):
        for name in ["src/App/bin/result.json", "src/App/obj/assets.json", "bin/notes.txt", "OBJ/file.json", ".vs/cache.json", "secret.pdb", "secret.jks", "artifacts/report.json", "tools/__pycache__/file.pyc"]:
            with self.subTest(name=name):
                self.assertTrue(policy.forbidden_path(name))

    def test_source_and_public_documents_are_allowed(self):
        for name in [".gitignore", "src/App/Program.cs", "src/App/Models/binocular.json", "docs/example.json", "README.md"]:
            with self.subTest(name=name):
                self.assertFalse(policy.forbidden_path(name))


if __name__ == "__main__":
    unittest.main()
