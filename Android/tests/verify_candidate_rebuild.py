"""Verify an exported source ZIP against Git and an APK against an independent build."""
import argparse
import hashlib
import json
from pathlib import Path
import subprocess
from zipfile import ZipFile


def file_hash(path):
    with path.open("rb") as stream:
        return hashlib.file_digest(stream, "sha256").hexdigest()


def entries(archive):
    names = [item.filename for item in archive.infolist() if not item.is_dir()]
    if len(set(names)) != len(names):
        raise ValueError("duplicate archive path")
    return set(names)


def verify(repo, source, apk, rebuilt):
    with ZipFile(source) as archive:
        rev = archive.read('ANDROID_SOURCE_REVISION.txt').decode('utf-8-sig').strip()
        meta = json.loads(archive.read('ANDROID_SOURCE_FILES.json').decode('utf-8-sig'))
        if meta['revision'] != rev:
            raise ValueError("revision mismatch")
        hashes = {}
        paths = ['Android', 'RustShell', 'Client', 'Branding/Android', 'LICENSE.txt',
                 'ANDROID_PARITY.md', 'PATCH_NOTES.md', 'RUST_SHELL.md']
        tree = subprocess.check_output(['git','-C',str(repo),'ls-tree','-rz',rev,'--',*paths])
        for row in tree.split(b'\0'):
            if row:
                header, path = row.split(b'\t', 1)
                hashes[path.decode()] = header.split()[2].decode()
        names = entries(archive)
        if names != set(hashes) | {'ANDROID_SOURCE_REVISION.txt','ANDROID_SOURCE_FILES.json'}:
            raise ValueError("source file list does not match runtime commit")
        if len(meta['files']) != len(hashes) or {f['path'] for f in meta['files']} != set(hashes):
            raise ValueError("source manifest file list mismatch")
        for item in meta['files']:
            name = item['path']
            data = archive.read(name)
            oid = hashlib.sha1(f'blob {len(data)}\0'.encode() + data).hexdigest()
            if oid != hashes[name] or len(data)!=item['bytes'] or hashlib.sha256(data).hexdigest()!=item['sha256'].lower():
                raise ValueError(f"source mismatch: {name}")
    with ZipFile(apk) as a, ZipFile(rebuilt) as b:
        files = entries(a)
        if files != entries(b):
            raise ValueError("APK file list mismatch")
        for name in files:
            with a.open(name) as left, b.open(name) as right:
                if hashlib.file_digest(left,'sha256').digest() != hashlib.file_digest(right,'sha256').digest():
                    raise ValueError(f"rebuilt APK differs: {name}")
    return dict(revision=rev, apk_bytes=apk.stat().st_size, apk_sha256=file_hash(apk),
                source_bytes=source.stat().st_size, source_sha256=file_hash(source),
                source_git_blobs=len(hashes), equal_rebuilt_entries=len(files),
                rebuilt_file_hash=file_hash(rebuilt))


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    for arg in ('repo','source','apk','rebuilt'):
        parser.add_argument(arg, type=Path)
    print(json.dumps(verify(**vars(parser.parse_args())), indent=2))
