"""Run: python3 -m unittest discover -s tools/ci -p test_documentation_workflow.py."""
from pathlib import Path
import re
import unittest
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[2]
WORKFLOW = ROOT / '.github/workflows/documentation-site.yml'


class DocumentationWorkflowTests(unittest.TestCase):
    def setUp(self):
        self.source = WORKFLOW.read_text()
        self.jobs = dict(re.findall(r'^  ([\w-]+):\n(.*?)(?=^  [\w-]+:\n|\Z)',
                                    self.source.split('jobs:\n', 1)[1], re.M | re.S))

    def test_native_and_browser_have_independent_workspaces(self):
        for job in ('build', 'documentation-tests'):
            self.assertIn('    needs: images\n', self.jobs[job])
            self.assertIn('uses: actions/checkout@', self.jobs[job])
            self.assertIn('ref: ${{ github.event.pull_request.head.sha || github.sha }}', self.jobs[job])
        self.assertNotIn('dotnet test', self.jobs['build'])
        self.assertNotIn('--publish-browser', self.jobs['documentation-tests'])

    def test_shared_native_dependencies_are_built_together(self):
        solution = ET.parse(ROOT / 'tools/docs/Documentation.Tests.slnx')
        projects = [p.attrib['Path'] for p in solution.findall('Project')]
        self.assertEqual(len(projects), 2)
        self.assertEqual({Path(p).name for p in projects},
                         {'Lumyte.Documentation.Tests.csproj', 'Lumyte.Documentation.Tests.Integration.csproj'})
        for project in projects:
            self.assertTrue((ROOT / 'tools/docs' / project).is_file())
        lane = self.jobs['documentation-tests']
        build = lane.index('dotnet build tools/docs/Documentation.Tests.slnx -c Release')
        for project in projects:
            command = f'dotnet test tests/Tools/Lumyte.Documentation.Tests/{Path(project).name} -c Release --no-build --no-restore'
            self.assertGreater(lane.index(command), build)
        self.assertNotIn('continue-on-error', lane)

    def test_browser_proof_and_publication_validation_remain_required(self):
        lane = self.jobs['build']
        self.assertIn('node tools/docs/deploy/validate.mjs artifacts/documentation-site', lane)
        self.assertIn('verify.mjs artifacts/documentation-site --capture-previews', lane)
        self.assertIn("LUMYTE_REQUIRE_SOFTWARE_WEBGPU: '1'", lane)
        self.assertNotIn('continue-on-error', lane)
        self.assertLess(lane.index('verify.mjs'), lane.index('name: documentation-site\n'))

    def test_deployment_waits_for_whole_workflow_success(self):
        deploy = (ROOT / '.github/workflows/documentation-deploy.yml').read_text()
        self.assertIn('workflows: [Documentation site]', deploy)
        self.assertIn("github.event.workflow_run.conclusion == 'success'", deploy)

    def test_superseded_runs_are_cancelled(self):
        self.assertIn('group: documentation-site-${{ github.event.pull_request.number || github.ref }}', self.source)
        self.assertIn('cancel-in-progress: true', self.source)

    def test_workflow_regressions_run_in_ci(self):
        self.assertIn('python3 -m unittest discover -s tools/ci -p test_documentation_workflow.py', self.jobs['images'])
        self.assertIn("'tools/ci/test_documentation_workflow.py'", self.source)
