import os, shutil, sys
src, dst = sys.argv[1:3]
if os.path.exists(dst):
    for root, dirs, files in os.walk(dst):
        for f in files:
            try: os.chmod(os.path.join(root, f), 0o666)
            except OSError: pass
    shutil.rmtree(dst, ignore_errors=True)
for root, dirs, files in os.walk(src):
    rel = os.path.relpath(root, src)
    out = dst if rel == '.' else os.path.join(dst, rel)
    os.makedirs(out, exist_ok=True)
    for f in files:
        try:
            shutil.copyfile(os.path.join(root, f), os.path.join(out, f))
        except OSError as ex:
            print('skip inaccessible ALSA config:', os.path.join(rel, f), ex)
