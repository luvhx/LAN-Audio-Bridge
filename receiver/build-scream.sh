#!/bin/sh
set -eu
cd /root/link3/scream-src
rm -rf build
mkdir -p build
cat > build/config.h <<'EOF'
#define PULSEAUDIO_ENABLE 0
#define ALSA_ENABLE 1
#define JACK_ENABLE 0
#define PCAP_ENABLE 0
#define SNDIO_ENABLE 0
EOF
# The tiny upstream receiver only needs these four C files for an ALSA-only
# build. alsa.c was changed locally so soft_resample=0 (refuse, never resample).
gcc -O2 -DNDEBUG -I. -Ibuild \
    -o build/scream scream.c network.c shmem.c raw.c alsa.c \
    -lasound -lm -lpthread
strip build/scream
ls -l build/scream
ldd build/scream || true
./build/scream -h 2>&1 | head -8 || true
