"""Keep the new engines' sessions/reports separate from existing Donnie and larp."""
import ast
from pathlib import Path
import sys
import tempfile
import unittest

SERVER = Path(__file__).resolve().parents[2] / 'servidor-online'
sys.path.insert(0, str(SERVER))
import relatorios
import boletim

PORTS = ('donnie-larp', 'donnie-larp-amd')


class DonnieLarpServerTests(unittest.TestCase):
    def test_daily_report_with_all_engines_keeps_discord_field_limits(self):
        stats = {'pcs': 26, 'pcs_before': 25, 'sessions': 26, 'minutes': 260,
                 'peak': {'online': 1, 'playing': 1},
                 'ports': {port: {'ok_rate': 100, 'pcs': 1, 'sessions': 1,
                                  'fps': None, 'best_version': None}
                           for port in boletim.PORT_ORDER},
                 'top_gpus': [{'gpu': 'Test GPU', 'pcs': 1, 'fps': None}]}
        message = boletim.message(stats)
        self.assertTrue(all(len(embed['fields']) <= 25 for embed in message['embeds']))
        names = [field['name'] for embed in message['embeds'] for field in embed['fields']]
        for port in PORTS:
            self.assertIn(relatorios.PORT_NAMES[port], names)

    def test_port_validation_and_public_names_preserve_engine_identity(self):
        for port in PORTS:
            self.assertEqual(relatorios.port_of(port), port)
            self.assertIn('Donnie', relatorios.PORT_NAMES[port])
            self.assertIn('larp', relatorios.PORT_NAMES[port])

    def test_all_server_registries_and_panel_accept_both_engines(self):
        for filename, symbol in [('online.py', 'PORTS'), ('videos.py', 'PORTS'),
                                 ('boletim.py', 'PORT_ORDER')]:
            tree = ast.parse((SERVER / filename).read_text(encoding='utf-8'))
            assignment = next(node for node in tree.body if isinstance(node, ast.Assign)
                              and any(isinstance(t, ast.Name) and t.id == symbol for t in node.targets))
            accepted = ast.literal_eval(assignment.value)
            for port in PORTS:
                self.assertIn(port, accepted, filename)
        panel = (SERVER / 'painel.js').read_text(encoding='utf-8')
        for port in PORTS:
            self.assertIn('key: "' + port + '"', panel)

    def test_sessions_are_stored_under_their_own_keys(self):
        with tempfile.TemporaryDirectory() as tmp:
            previous = relatorios._db, relatorios.DATA_DIR, relatorios.DB_PATH
            relatorios._db = None
            relatorios.DATA_DIR = tmp
            relatorios.DB_PATH = str(Path(tmp) / 'test.db')
            try:
                for port in (*PORTS, 'donnie', 'donnieamd', 'larp', 'larpamd'):
                    relatorios.add_session({'port': port, 'result': 'ok', 'minutes': 5})
                stored = {row['port'] for row in relatorios.db().execute('SELECT port FROM sessions')}
                self.assertEqual(stored, {*PORTS, 'donnie', 'donnieamd', 'larp', 'larpamd'})
            finally:
                if relatorios._db is not None:
                    relatorios._db.close()
                relatorios._db, relatorios.DATA_DIR, relatorios.DB_PATH = previous


if __name__ == '__main__':
    unittest.main()
