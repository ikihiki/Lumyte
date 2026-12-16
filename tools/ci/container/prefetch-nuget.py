#!/usr/bin/env python3
"""Restore the complete central NuGet inventory independently of main's graph."""
import argparse
from pathlib import Path
import shutil
import subprocess
import tempfile
import xml.etree.ElementTree as ET

parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument('packages', type=Path)
parser.add_argument('config', type=Path)
args = parser.parse_args()
# Outside the checkout: no Directory.Build imports or product/native build hooks.
with tempfile.TemporaryDirectory(prefix='lumyte-central-nuget-') as directory:
    root = Path(directory)
    shutil.copyfile(args.packages, root / 'Directory.Packages.props')
    solution = ET.Element('Solution')
    for package in ET.parse(args.packages).iter('PackageVersion'):
        # The setup smoke package is produced locally, never fetched from NuGet.
        if package.get('LumyteImagePrefetch') == 'false':
            continue
        name = package.attrib['Include']
        project = ET.Element('Project', Sdk='Microsoft.NET.Sdk')
        properties = ET.SubElement(project, 'PropertyGroup')
        ET.SubElement(properties, 'TargetFramework').text = 'net10.0'
        ET.SubElement(properties, 'EnableDefaultItems').text = 'false'
        ET.SubElement(properties, 'NuGetAudit').text = 'false'
        items = ET.SubElement(project, 'ItemGroup')
        ET.SubElement(items, 'PackageReference', Include=name)
        path = root / name / ('Lumyte.DependencyInventory.' + name + '.csproj')
        path.parent.mkdir()
        ET.ElementTree(project).write(path, encoding='utf-8')
        ET.SubElement(solution, 'Project', Path=path.relative_to(root).as_posix())
    path = root / 'Inventory.slnx'
    ET.ElementTree(solution).write(path, encoding='utf-8')
    # Isolated project graphs avoid introducing artificial package downgrades.
    # Cache both supported Direct3D package versions, not just the default channel.
    for channel in ('Stable', 'Preview'):
        subprocess.run(['dotnet', 'restore', str(path), '--configfile',
                        str(args.config.resolve()), '-p:LumyteAgilityChannel=' + channel],
                       check=True)
