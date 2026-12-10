"""O vigia dos ports: todo workflow agendado (backup ou compilação) está na lista dele."""
import os
import re
import sys
import unittest

sys.path.insert(0, os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
import online

WORKFLOWS = os.path.join(os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__)))), ".github", "workflows")


class VigiaTests(unittest.TestCase):
    def test_every_scheduled_workflow_is_watched(self):
        # o agendamento do GitHub pula a maior parte dos horários: sem o vigia, um port fica um dia sem a versão nova
        # (o VODKA v0.5.1, em 10/12/2026, porque o backup-vodka.yml não estava na lista)
        scheduled = sorted(f for f in os.listdir(WORKFLOWS) if f.endswith(".yml")
                           and re.search(r"^\s*schedule:", open(os.path.join(WORKFLOWS, f), encoding="utf-8").read(), re.M))
        self.assertTrue(scheduled)
        self.assertEqual([f for f in scheduled if f not in online.WATCH_WORKFLOWS], [])

    def test_watched_workflows_exist(self):
        self.assertEqual([f for f in online.WATCH_WORKFLOWS if not os.path.exists(os.path.join(WORKFLOWS, f))], [])


if __name__ == "__main__":
    unittest.main()
