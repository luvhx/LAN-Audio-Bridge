#define _GNU_SOURCE
#include <arpa/inet.h>
#include <ctype.h>
#include <errno.h>
#include <fcntl.h>
#include <netinet/in.h>
#include <signal.h>
#include <stdarg.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <sys/resource.h>
#include <sys/socket.h>
#include <sys/stat.h>
#include <sys/types.h>
#include <sys/wait.h>
#include <time.h>
#include <unistd.h>

#define VERSION "1.0.0"
#define MODULE_DIR "/data/adb/modules/link3_audio_bridge"
#define DATA_DIR "/data/adb/link3-audio"
#define CONFIG_FILE DATA_DIR "/config.conf"
#define RECEIVER_PID_FILE DATA_DIR "/receiver.pid"
#define SUPERVISOR_PID_FILE DATA_DIR "/supervisor.pid"
#define DISCOVERY_PID_FILE DATA_DIR "/discovery.pid"
#define AGENT_PID_FILE DATA_DIR "/agent.pid"
#define RECEIVER_LOG DATA_DIR "/receiver.log"
#define DISCOVERY_PORT 4012

typedef struct {
    int receiver_port;
    int control_port;
    int latency_ms;
    char device[96];
    char format[24];
    int rate;
    int channels;
    char policy[16]; /* source = preserve 48k; max = DAC highest PCM ceiling */
    char backend[16]; /* android = AudioTrack/USB HAL; alsa = legacy direct hw */
} Config;

static volatile sig_atomic_t keep_running = 1;

static void on_term(int sig) {
    (void)sig;
    keep_running = 0;
}

static void log_line(const char *fmt, ...) {
    char stamp[32];
    time_t now = time(NULL);
    struct tm tm;
    localtime_r(&now, &tm);
    strftime(stamp, sizeof(stamp), "%Y-%m-%d %H:%M:%S", &tm);
    fprintf(stderr, "[%s] ", stamp);
    va_list ap;
    va_start(ap, fmt);
    vfprintf(stderr, fmt, ap);
    va_end(ap);
    fputc('\n', stderr);
    fflush(stderr);
}

static void trim(char *s) {
    size_t n = strlen(s);
    while (n > 0 && (s[n - 1] == '\n' || s[n - 1] == '\r' || isspace((unsigned char)s[n - 1]))) s[--n] = 0;
    size_t i = 0;
    while (s[i] && isspace((unsigned char)s[i])) i++;
    if (i) memmove(s, s + i, strlen(s + i) + 1);
}

static int read_small_file(const char *path, char *buf, size_t size) {
    if (size == 0) return -1;
    buf[0] = 0;
    FILE *f = fopen(path, "r");
    if (!f) return -1;
    size_t n = fread(buf, 1, size - 1, f);
    fclose(f);
    buf[n] = 0;
    return 0;
}

static int write_small_file(const char *path, const char *text) {
    FILE *f = fopen(path, "w");
    if (!f) return -1;
    fputs(text, f);
    fflush(f);
    fclose(f);
    return 0;
}

static void set_default_config(Config *c) {
    c->receiver_port = 4010;
    c->control_port = 4011;
    c->latency_ms = 500;
    strcpy(c->device, "auto");
    strcpy(c->format, "auto");
    c->rate = 0;
    c->channels = 0;
    strcpy(c->policy, "source");
    strcpy(c->backend, "android");
}

static void load_config(Config *c) {
    set_default_config(c);
    FILE *f = fopen(CONFIG_FILE, "r");
    if (!f) return;
    char line[256];
    while (fgets(line, sizeof(line), f)) {
        trim(line);
        if (!line[0] || line[0] == '#') continue;
        char *eq = strchr(line, '=');
        if (!eq) continue;
        *eq++ = 0;
        trim(line);
        trim(eq);
        int v = atoi(eq);
        if (!strcmp(line, "latency_ms") && v >= 100 && v <= 3000) c->latency_ms = v;
        else if (!strcmp(line, "receiver_port") && v >= 1024 && v <= 65535) c->receiver_port = v;
        else if (!strcmp(line, "control_port") && v >= 1024 && v <= 65535) c->control_port = v;
        else if (!strcmp(line, "rate") && (v == 0 || (v >= 8000 && v <= 384000))) c->rate = v;
        else if (!strcmp(line, "channels") && (v == 0 || (v >= 1 && v <= 8))) c->channels = v;
        else if (!strcmp(line, "device") && *eq) {
            strncpy(c->device, eq, sizeof(c->device) - 1);
            c->device[sizeof(c->device) - 1] = 0;
        } else if (!strcmp(line, "format") && *eq) {
            strncpy(c->format, eq, sizeof(c->format) - 1);
            c->format[sizeof(c->format) - 1] = 0;
        } else if (!strcmp(line, "policy") && *eq) {
            if (!strcmp(eq, "max") || !strcmp(eq, "source")) {
                strncpy(c->policy, eq, sizeof(c->policy) - 1);
                c->policy[sizeof(c->policy) - 1] = 0;
            }
        } else if (!strcmp(line, "backend") && *eq) {
            if (!strcmp(eq, "android") || !strcmp(eq, "alsa")) {
                strncpy(c->backend, eq, sizeof(c->backend) - 1);
                c->backend[sizeof(c->backend) - 1] = 0;
            }
        }
    }
    fclose(f);
}

static void save_config(const Config *c) {
    char temp[256];
    snprintf(temp, sizeof(temp), CONFIG_FILE ".tmp");
    FILE *f = fopen(temp, "w");
    if (!f) {
        log_line("cannot write config: %s", strerror(errno));
        return;
    }
    fprintf(f, "# Link3 Audio Bridge runtime configuration\n");
    fprintf(f, "latency_ms=%d\n", c->latency_ms);
    fprintf(f, "receiver_port=%d\n", c->receiver_port);
    fprintf(f, "control_port=%d\n", c->control_port);
    fprintf(f, "device=%s\n", c->device);
    fprintf(f, "format=%s\n", c->format[0] ? c->format : "auto");
    fprintf(f, "rate=%d\n", c->rate);
    fprintf(f, "channels=%d\n", c->channels);
    fprintf(f, "policy=%s\n", c->policy);
    fprintf(f, "backend=%s\n", c->backend);
    fflush(f);
    fsync(fileno(f));
    fclose(f);
    chmod(temp, 0600);
    rename(temp, CONFIG_FILE);
}

static int detect_usb_card(char *id, size_t id_size, int *card_number) {
    for (int n = 0; n < 32; n++) {
        char path[128];
        snprintf(path, sizeof(path), "/proc/asound/card%d/usbbus", n);
        if (access(path, F_OK) != 0) continue;
        snprintf(path, sizeof(path), "/proc/asound/card%d/id", n);
        char candidate[64];
        if (read_small_file(path, candidate, sizeof(candidate)) != 0) continue;
        trim(candidate);
        if (!candidate[0]) continue;
        // New kernels (for example Android 14 / Linux 6.1) may expose the
        // USB card and /dev/snd node without creating the legacy
        // /proc/asound/cardN/pcm0p directory. Require either proc view and
        // always require the actual ALSA playback node.
        snprintf(path, sizeof(path), "/proc/asound/card%d/pcm0p", n);
        int has_proc = access(path, F_OK) == 0;
        snprintf(path, sizeof(path), "/dev/snd/pcmC%dD0p", n);
        int has_node = access(path, F_OK) == 0;
        if (!has_node && !has_proc) continue;
        snprintf(id, id_size, "%s", candidate);
        *card_number = n;
        return 0;
    }
    return -1;
}

// True only when the kernel advertises a native S32_LE playback alt-set that
// includes 48000 Hz. Link3 qualifies. Other DACs use ALSA's plughw converter.
static int dac_supports_native_s32_48(int card_number) {
    char path[160];
    snprintf(path, sizeof(path), "/proc/asound/card%d/stream0", card_number);
    char *text = (char *)malloc(131072);
    if (!text) return 0;
    if (read_small_file(path, text, 131072) != 0) { free(text); return 0; }
    int playback = 0, saw_s32 = 0, native = 0;
    char *line = text;
    while (line && *line) {
        while (*line == ' ' || *line == '\t') line++;
        if (!strncmp(line, "Playback:", 9)) playback = 1;
        else if (!strncmp(line, "Capture:", 8)) playback = 0;
        else if (playback && !strncmp(line, "Format:", 7)) {
            saw_s32 = strstr(line, "S32_LE") != NULL;
        } else if (playback && !strncmp(line, "Rates:", 6)) {
            if (saw_s32 && strstr(line, "48000")) { native = 1; break; }
            saw_s32 = 0;
        }
        char *nl = strchr(line, '\n');
        line = nl ? nl + 1 : NULL;
    }
    free(text);
    return native;
}

// Choose the highest PCM capability advertised by the DAC's Playback
// alternate settings. This is intentionally opt-in ("policy=max"): the input
// remains Windows 48 kHz audio, so a 768 kHz DAC needs ALSA upsampling.
static int dac_best_pcm(int card_number, char *fmt, size_t fmt_size, int *rate, int *channels) {
    char path[160];
    snprintf(path, sizeof(path), "/proc/asound/card%d/stream0", card_number);
    char *text = (char *)malloc(131072);
    if (!text) return -1;
    if (read_small_file(path, text, 131072) != 0) { free(text); return -1; }
    char *p = strstr(text, "Playback:");
    if (!p) { free(text); return -1; }
    p += 9;
    char cur_fmt[32] = "", best_fmt[32] = "";
    int cur_channels = 0, best_channels = 0, best_rate = 0, best_bits = -1;
    while (p && *p) {
        while (*p == ' ' || *p == '\t') p++;
        if (!strncmp(p, "Capture:", 8)) break;
        if (!strncmp(p, "Format:", 7)) {
            char *v = p + 7;
            while (*v == ' ' || *v == '\t') v++;
            size_t n = 0;
            while (*v && !isspace((unsigned char)*v) && n + 1 < sizeof(cur_fmt)) cur_fmt[n++] = *v++;
            cur_fmt[n] = 0;
            cur_channels = 0;
        } else if (!strncmp(p, "Channels:", 9)) {
            cur_channels = atoi(p + 9);
        } else if (!strncmp(p, "Rates:", 6) && cur_fmt[0]) {
            int max_rate = 0;
            char *v = p + 6;
            char *end = strchr(v, '\n');
            if (!end) end = v + strlen(v);
            while (v < end) {
                while (v < end && (*v == ' ' || *v == '\t' || *v == ',')) v++;
                if (v >= end || !isdigit((unsigned char)*v)) break;
                long r = strtol(v, &v, 10);
                if (r > max_rate) max_rate = (int)r;
            }
            int bits = -1;
            if (!strncmp(cur_fmt, "S32_", 4)) bits = 32;
            else if (!strncmp(cur_fmt, "S24_", 4)) bits = 24;
            else if (!strncmp(cur_fmt, "S16_", 4)) bits = 16;
            if (bits > 0 && max_rate > 0 && cur_channels > 0 &&
                (bits > best_bits ||
                 (bits == best_bits && max_rate > best_rate) ||
                 (bits == best_bits && max_rate == best_rate && cur_channels > best_channels))) {
                best_bits = bits; best_rate = max_rate; best_channels = cur_channels;
                snprintf(best_fmt, sizeof(best_fmt), "%s", cur_fmt);
            }
        }
        char *nl = strchr(p, '\n');
        p = nl ? nl + 1 : NULL;
    }
    free(text);
    if (!best_fmt[0]) return -1;
    snprintf(fmt, fmt_size, "%s", best_fmt);
    *rate = best_rate;
    *channels = best_channels;
    return 0;
}

// Some Android 14 kernels omit /proc/asound/cardN/pcm0p/sub0 while still
// exporting the USB Audio stream. Report the negotiated DAC view from stream0
// as a read-only fallback so the Web UI does not display an attached DAC as
// "waiting for data" forever.
static void fill_status_from_stream0(int card_number, const Config *cfg, char *fmt, size_t fmt_size,
                                     char *rate, size_t rate_size, char *channels, size_t channels_size,
                                     char *state, size_t state_size) {
    char path[160];
    snprintf(path, sizeof(path), "/proc/asound/card%d/stream0", card_number);
    char *text = (char *)malloc(131072);
    if (!text) return;
    if (read_small_file(path, text, 131072) != 0) { free(text); return; }
    char *p = strstr(text, "Playback:");
    if (!p) { free(text); return; }
    p += 9;
    char parsed_format[32] = "", parsed_channels[16] = "", raw_state[32] = "";
    while (p && *p) {
        char *nl = strchr(p, '\n');
        if (!strncmp(p, "Capture:", 8)) break;
        while (*p == ' ' || *p == '\t') p++;
        char *v = NULL;
        if (!strncmp(p, "Status:", 7) && !raw_state[0]) v = p + 7;
        else if (!strncmp(p, "Format:", 7) && !parsed_format[0]) v = p + 7;
        else if (!strncmp(p, "Channels:", 9) && !parsed_channels[0]) v = p + 9;
        if (v) {
            while (*v == ' ' || *v == '\t') v++;
            char *dst = (p[0] == 'S' ? raw_state : (p[0] == 'F' ? parsed_format : parsed_channels));
            size_t max = p[0] == 'S' ? sizeof(raw_state) : (p[0] == 'F' ? sizeof(parsed_format) : sizeof(parsed_channels));
            size_t n = 0;
            while (*v && *v != '\r' && *v != '\n' && !isspace((unsigned char)*v) && n + 1 < max) dst[n++] = *v++;
            dst[n] = 0;
        }
        p = nl ? nl + 1 : NULL;
    }
    free(text);
    if (raw_state[0]) {
        if (!strcmp(raw_state, "Running")) snprintf(state, state_size, "RUNNING");
        else if (!strcmp(raw_state, "Stop")) snprintf(state, state_size, "PREPARED");
    }
    if (!fmt[0]) {
        if (cfg->format[0] && strcmp(cfg->format, "auto") != 0)
            snprintf(fmt, fmt_size, "%s", cfg->format);
        else if (parsed_format[0])
            snprintf(fmt, fmt_size, "%s", parsed_format);
    }
    if (!rate[0] || atoi(rate) == 0) snprintf(rate, rate_size, "%d", cfg->rate > 0 ? cfg->rate : 48000);
    if (!channels[0] || atoi(channels) == 0) {
        if (cfg->channels > 0) snprintf(channels, channels_size, "%d", cfg->channels);
        else snprintf(channels, channels_size, "%s", parsed_channels[0] ? parsed_channels : "2");
    }
}

static int output_is_forced(const Config *cfg) {
    return (cfg->format[0] && strcmp(cfg->format, "auto") != 0) || cfg->rate > 0 || cfg->channels > 0;
}

static int policy_is_max(const Config *cfg) {
    return cfg->policy[0] && !strcmp(cfg->policy, "max");
}

static void make_effective_output(int card_number, const Config *cfg, Config *eff) {
    *eff = *cfg;
    if (!output_is_forced(cfg) && policy_is_max(cfg)) {
        char best_fmt[24] = "";
        int best_rate = 0, best_channels = 0;
        if (dac_best_pcm(card_number, best_fmt, sizeof(best_fmt), &best_rate, &best_channels) == 0) {
            snprintf(eff->format, sizeof(eff->format), "%s", best_fmt);
            eff->rate = best_rate;
            eff->channels = best_channels;
        }
    }
}

static void describe_output(int card_number, const Config *cfg, const Config *eff, char *mode, size_t mode_size,
                            char *device, size_t device_size) {
    if (!strcmp(cfg->backend, "android")) {
        snprintf(mode, mode_size, "android");
        snprintf(device, device_size, "AudioTrack/USB HAL");
        return;
    }
    if (output_is_forced(cfg)) {
        snprintf(mode, mode_size, "forced");
        snprintf(device, device_size, "lanforce");
        return;
    }
    if (policy_is_max(cfg) && output_is_forced(eff)) {
        snprintf(mode, mode_size, "max");
        snprintf(device, device_size, "lanforce");
        return;
    }
    if (cfg->device[0] && strcmp(cfg->device, "auto") != 0) {
        snprintf(mode, mode_size, "manual");
        snprintf(device, device_size, "%s", cfg->device);
    } else if (dac_supports_native_s32_48(card_number)) {
        snprintf(mode, mode_size, "direct");
        snprintf(device, device_size, "hw:%d,0", card_number);
    } else {
        snprintf(mode, mode_size, "compat_plug");
        snprintf(device, device_size, "plughw:%d,0", card_number);
    }
}

static void write_forced_alsa_config(int card_number, const Config *cfg) {
    char path[256];
    snprintf(path, sizeof(path), DATA_DIR "/alsa-force.conf");
    if (!output_is_forced(cfg)) { unlink(path); return; }
    char temp[280];
    snprintf(temp, sizeof(temp), "%s.tmp", path);
    FILE *f = fopen(temp, "w");
    if (!f) return;
    fprintf(f, "</data/adb/modules/link3_audio_bridge/share/alsa/alsa.conf>\n");
    fprintf(f, "pcm.lanforce {\n    type plug\n    slave {\n");
    if (cfg->device[0] && strcmp(cfg->device, "auto") != 0)
        fprintf(f, "        pcm \"%s\"\n", cfg->device);
    else
        fprintf(f, "        pcm \"hw:%d,0\"\n", card_number);
    if (cfg->format[0] && strcmp(cfg->format, "auto") != 0) fprintf(f, "        format \"%s\"\n", cfg->format);
    if (cfg->rate > 0) fprintf(f, "        rate %d\n", cfg->rate);
    if (cfg->channels > 0) fprintf(f, "        channels %d\n", cfg->channels);
    fprintf(f, "    }\n}\n");
    fclose(f);
    chmod(temp, 0600);
    rename(temp, path);
}

static pid_t read_pid(const char *path) {
    char buf[64];
    if (read_small_file(path, buf, sizeof(buf)) != 0) return 0;
    trim(buf);
    return (pid_t)strtol(buf, NULL, 10);
}

static void write_pid(const char *path, pid_t pid) {
    char buf[64];
    if (pid <= 0) strcpy(buf, "0\n");
    else snprintf(buf, sizeof(buf), "%ld\n", (long)pid);
    write_small_file(path, buf);
}

static int process_alive(pid_t pid) {
    if (pid <= 0) return 0;
    if (kill(pid, 0) != 0) return 0;
    char path[64];
    snprintf(path, sizeof(path), "/proc/%ld/stat", (long)pid);
    char statbuf[512];
    if (read_small_file(path, statbuf, sizeof(statbuf)) != 0) return 0;
    char *paren = strrchr(statbuf, ')');
    if (paren && paren[1] == ' ' && paren[2] == 'Z') return 0;
    return 1;
}

static void severity_nice(void) {
    /* Android may cap negative nice values for a non-System UID, failure is fine. */
    (void)setpriority(PRIO_PROCESS, 0, -10);
}

static void supervisor_loop(void) {
    signal(SIGTERM, SIG_DFL);
    signal(SIGINT, SIG_DFL);
    write_pid(SUPERVISOR_PID_FILE, getpid());
    for (;;) {
        Config cfg;
        load_config(&cfg);
        char card_id[64];
        int card_number = -1;
        if (detect_usb_card(card_id, sizeof(card_id), &card_number) != 0) {
            write_pid(RECEIVER_PID_FILE, 0);
            sleep(2);
            continue;
        }
        Config eff;
        make_effective_output(card_number, &cfg, &eff);
        char device[160], mode[32];
        describe_output(card_number, &cfg, &eff, mode, sizeof(mode), device, sizeof(device));
        write_forced_alsa_config(card_number, &eff);

        pid_t pid = fork();
        if (pid == 0) {
            setsid();
            int fd = open(RECEIVER_LOG, O_WRONLY | O_CREAT | O_APPEND, 0644);
            if (fd >= 0) {
                dup2(fd, STDOUT_FILENO);
                dup2(fd, STDERR_FILENO);
                if (fd > STDERR_FILENO) close(fd);
            }
            severity_nice();
            setenv("ALSA_CONFIG_PATH", output_is_forced(&eff) ? DATA_DIR "/alsa-force.conf" : MODULE_DIR "/share/alsa/alsa.conf", 1);
            if (output_is_forced(&eff)) setenv("LANAUDIO_ALLOW_CONVERSION", "1", 1);
            else unsetenv("LANAUDIO_ALLOW_CONVERSION");
            char latency[24];
            snprintf(latency, sizeof(latency), "%d", cfg.latency_ms);
            char port[24];
            snprintf(port, sizeof(port), "%d", cfg.receiver_port);
            if (!strcmp(cfg.backend, "android")) {
                const char *app_process = "/system/bin/app_process";
                setenv("CLASSPATH", MODULE_DIR "/lib/lanaudio-android.jar", 1);
                char tcpPort[24];
                snprintf(tcpPort, sizeof(tcpPort), "%d", cfg.receiver_port + 3);
                char *android_argv[] = {
                    (char *)app_process, (char *)"/system/bin",
                    (char *)"com.lanaudio.bridge.AudioTrackReceiver",
                    (char *)"-p", port, (char *)"-t", latency, (char *)"-q", tcpPort, NULL
                };
                execv(app_process, android_argv);
                dprintf(2, "execv %s failed: %s\n", app_process, strerror(errno));
                _exit(127);
            }
            const char *loader = MODULE_DIR "/lib/ld-musl-aarch64.so.1";
            const char *libpath = MODULE_DIR "/lib";
            const char *receiver = MODULE_DIR "/bin/link3-receiver";
            char *argv[] = {
                (char *)loader, (char *)"--library-path", (char *)libpath, (char *)receiver,
                (char *)"-u", (char *)"-p", port, (char *)"-o", (char *)"alsa",
                (char *)"-d", device, (char *)"-t", latency, (char *)"-v", NULL
            };
            execv(loader, argv);
            dprintf(2, "execv %s failed: %s\n", loader, strerror(errno));
            _exit(127);
        }
        if (pid < 0) {
            write_pid(RECEIVER_PID_FILE, 0);
            sleep(2);
            continue;
        }
        write_pid(RECEIVER_PID_FILE, pid);
        int status = 0;
        while (waitpid(pid, &status, 0) < 0 && errno == EINTR) {}
        write_pid(RECEIVER_PID_FILE, 0);
        sleep(2);
    }
}

static int find_value(const char *text, const char *key, char *out, size_t out_size) {
    if (out_size == 0) return -1;
    out[0] = 0;
    const char *line = text;
    size_t klen = strlen(key);
    while (*line) {
        while (*line == ' ' || *line == '\t') line++;
        if (!strncmp(line, key, klen)) {
            const char *p = line + klen;
            while (*p == ' ' || *p == '\t') p++;
            if (*p == ':') {
                p++;
                while (*p == ' ' || *p == '\t') p++;
                size_t n = 0;
                while (*p && *p != '\n' && *p != '\r' && !isspace((unsigned char)*p) && n + 1 < out_size)
                    out[n++] = *p++;
                out[n] = 0;
                return n ? 0 : -1;
            }
        }
        const char *nl = strchr(line, '\n');
        if (!nl) break;
        line = nl + 1;
    }
    return -1;
}

static long count_errors(void) {
    FILE *f = fopen(RECEIVER_LOG, "r");
    if (!f) return 0;
    const char needle[] = "LINK3_ALSA_ERROR";
    const size_t nlen = sizeof(needle) - 1;
    char buf[8192 + 32];
    size_t carry = 0;
    long count = 0;
    size_t got;
    while ((got = fread(buf + carry, 1, 8192, f)) > 0) {
        size_t total = got + carry;
        for (size_t i = 0; i + nlen <= total; i++)
            if (!memcmp(buf + i, needle, nlen)) count++;
        carry = total >= nlen ? nlen - 1 : total;
        memmove(buf, buf + total - carry, carry);
    }
    fclose(f);
    return count;
}

static void json_escape(const char *in, char *out, size_t out_size) {
    size_t j = 0;
    for (size_t i = 0; in && in[i] && j + 2 < out_size; i++) {
        unsigned char c = (unsigned char)in[i];
        if (c == '"' || c == '\\') {
            if (j + 2 >= out_size) break;
            out[j++] = '\\';
            out[j++] = (char)c;
        } else if (c >= 0x20) {
            out[j++] = (char)c;
        }
    }
    out[j] = 0;
}

// The newest kernels omit the PCM proc rate, so read the receiver's last
// successful format switch since its most recent start. This records the rate
// actually negotiated by the Windows endpoint (for example 192000).
static int receiver_current_rate(int *rate, char *fmt, size_t fmt_size, int *channels) {
    FILE *f = fopen(RECEIVER_LOG, "r");
    if (!f) return 0;
    long size;
    if (fseek(f, 0, SEEK_END) != 0 || (size = ftell(f)) < 0) { fclose(f); return 0; }
    long span = size > 262144 ? 262144 : size;
    if (fseek(f, size - span, SEEK_SET) != 0) { fclose(f); return 0; }
    char *buf = (char *)malloc((size_t)span + 1);
    if (!buf) { fclose(f); return 0; }
    size_t got = fread(buf, 1, (size_t)span, f);
    fclose(f); buf[got] = 0;
    char *start = NULL, *p = buf;
    while ((p = strstr(p, "Starting unicast receiver")) != NULL) { start = p; p++; }
    int found = 0, r = 0, bits = 0, ch = 0;
    if (start) {
        p = start;
        while ((p = strstr(p, "Switched format to sample rate ")) != NULL) {
            if (sscanf(p, "Switched format to sample rate %d, sample size %d and %d channels", &r, &bits, &ch) == 3) {
                found = 1; p++;
            } else break;
        }
    }
    free(buf);
    if (!found) return 0;
    *rate = r; *channels = ch;
    snprintf(fmt, fmt_size, "%s", bits == 33 ? "FLOAT32" : (bits == 32 ? "S32_LE" : (bits == 24 ? "S24_3LE" : (bits == 16 ? "S16_LE" : "PCM"))));
    return 1;
}

typedef struct {
    long underruns;
    long capacity_frames;
    long inserted_frames;
    long elapsed_ms;
} ReceiverStats;

// Read-only telemetry from the AudioTrack receiver's latest periodic line.
// Older receiver builds do not have the trailing fields; callers then get 0.
static int receiver_android_stats(ReceiverStats *out) {
    memset(out, 0, sizeof(*out));
    FILE *f = fopen(RECEIVER_LOG, "r");
    if (!f) return 0;
    long size;
    if (fseek(f, 0, SEEK_END) != 0 || (size = ftell(f)) < 0) { fclose(f); return 0; }
    long span = size > 262144 ? 262144 : size;
    if (fseek(f, size - span, SEEK_SET) != 0) { fclose(f); return 0; }
    char *buf = (char *)malloc((size_t)span + 1);
    if (!buf) { fclose(f); return 0; }
    size_t got = fread(buf, 1, (size_t)span, f);
    fclose(f); buf[got] = 0;
    char *p = buf, *last = NULL;
    while ((p = strstr(p, "LANAUDIO_ANDROID packets=")) != NULL) { last = p; p++; }
    int found = 0;
    if (last) {
        long packets, underruns = 0, capacity = 0, inserted = 0, elapsed = 0;
        int rate, state;
        unsigned long long head;
        int n = sscanf(last,
            "LANAUDIO_ANDROID packets=%ld rate=%d playbackHead=%llu state=%d underruns=%ld bufferFrames=%ld insertedFrames=%ld elapsedMs=%ld",
            &packets, &rate, &head, &state, &underruns, &capacity, &inserted, &elapsed);
        if (n == 8) {
            out->underruns = underruns;
            out->capacity_frames = capacity;
            out->inserted_frames = inserted;
            out->elapsed_ms = elapsed;
            found = 1;
        }
    }
    free(buf);
    return found;
}

static void status_json(Config *cfg, char *out, size_t out_size) {
    load_config(cfg);
    pid_t pid = read_pid(RECEIVER_PID_FILE);
    int running = process_alive(pid);
    char card_id[64] = "";
    int card_number = -1;
    int present = detect_usb_card(card_id, sizeof(card_id), &card_number) == 0;
    char fmt[32] = "", rate[32] = "", channels[32] = "", state[32] = "", delay[32] = "0", buffer[32] = "0";
    Config eff = *cfg;
    if (present) make_effective_output(card_number, cfg, &eff);
    if (present) {
        char path[160], text[4096];
        snprintf(path, sizeof(path), "/proc/asound/card%d/pcm0p/sub0/hw_params", card_number);
        if (read_small_file(path, text, sizeof(text)) != 0) text[0] = 0;
        find_value(text, "format", fmt, sizeof(fmt));
        find_value(text, "rate", rate, sizeof(rate));
        find_value(text, "channels", channels, sizeof(channels));
        find_value(text, "buffer_size", buffer, sizeof(buffer));
        snprintf(path, sizeof(path), "/proc/asound/card%d/pcm0p/sub0/status", card_number);
        if (read_small_file(path, text, sizeof(text)) != 0) text[0] = 0;
        find_value(text, "state", state, sizeof(state));
        find_value(text, "delay", delay, sizeof(delay));
    }
    if (present && !fmt[0])
        fill_status_from_stream0(card_number, &eff, fmt, sizeof(fmt), rate, sizeof(rate),
                                 channels, sizeof(channels), state, sizeof(state));
    if (!running && !strcmp(state, "PREPARED")) state[0] = 0;
    if (present && running) {
        int actual_rate = 0, actual_channels = 0;
        char actual_fmt[32] = "";
        if (receiver_current_rate(&actual_rate, actual_fmt, sizeof(actual_fmt), &actual_channels)) {
            snprintf(fmt, sizeof(fmt), "%s", actual_fmt);
            snprintf(rate, sizeof(rate), "%d", actual_rate);
            snprintf(channels, sizeof(channels), "%d", actual_channels);
        }
    }
    char dac_fmt[24] = "";
    int dac_rate = 0, dac_channels = 0;
    if (present) dac_best_pcm(card_number, dac_fmt, sizeof(dac_fmt), &dac_rate, &dac_channels);
    int actual_rate_value = atoi(rate);
    int buffer_frames = atoi(buffer);
    ReceiverStats stats;
    int have_stats = receiver_android_stats(&stats);
    if (!strcmp(cfg->backend, "android")) {
        int effective_ms = cfg->latency_ms < 200 ? 200 : cfg->latency_ms;
        buffer_frames = effective_ms * (actual_rate_value > 0 ? actual_rate_value : (eff.rate > 0 ? eff.rate : 48000)) / 1000;
        if (have_stats && stats.capacity_frames > 0) buffer_frames = (int)stats.capacity_frames;
    } else if (buffer_frames <= 0) {
        buffer_frames = cfg->latency_ms * (actual_rate_value > 0 ? actual_rate_value : (eff.rate > 0 ? eff.rate : 48000)) / 1000;
    }
    char wake[2048] = "";
    read_small_file("/sys/power/wake_lock", wake, sizeof(wake));
    int wakelock = strstr(wake, "link3_lan_audio") != NULL;
    char escaped_id[160];
    json_escape(card_id, escaped_id, sizeof(escaped_id));
    char mode[32] = "", output_device[160] = "", escaped_device[320] = "";
    if (present) describe_output(card_number, cfg, &eff, mode, sizeof(mode), output_device, sizeof(output_device));
    json_escape(output_device, escaped_device, sizeof(escaped_device));
    long errors = count_errors();
    snprintf(out, out_size,
        "{\"ok\":true,\"version\":\"%s\",\"receiver_pid\":%ld,\"receiver_running\":%s,"
        "\"latency_ms\":%d,\"buffer_frames\":%d,\"pcm_present\":%s,\"pcm_card\":%d,\"pcm_id\":\"%s\","
        "\"pcm_format\":\"%s\",\"pcm_rate\":%d,\"pcm_channels\":%d,\"pcm_state\":\"%s\","
        "\"delay_frames\":%ld,\"wakelock\":%s,\"log_errors\":%ld,"
        "\"output_mode\":\"%s\",\"output_device\":\"%s\",\"policy\":\"%s\",\"backend\":\"%s\",\"force_device\":\"%s\",\"force_format\":\"%s\",\"force_rate\":%d,\"force_channels\":%d,"
        "\"dac_max_format\":\"%s\",\"dac_max_rate\":%d,\"dac_max_channels\":%d,"
        "\"underruns\":%ld,\"inserted_frames\":%ld,\"receiver_elapsed_ms\":%ld,\"has_android_stats\":%s,"
        "\"receiver_port\":%d,\"control_port\":%d}",
        VERSION,
        running ? (long)pid : 0L, running ? "true" : "false",
        cfg->latency_ms, buffer_frames,
        present ? "true" : "false", present ? card_number : -1, escaped_id,
        fmt, atoi(rate), atoi(channels), state,
        atol(delay), wakelock ? "true" : "false", errors, mode, escaped_device, cfg->policy, cfg->backend, cfg->device, cfg->format[0] ? cfg->format : "auto", cfg->rate, cfg->channels,
        dac_fmt, dac_rate, dac_channels, stats.underruns, stats.inserted_frames, stats.elapsed_ms, have_stats ? "true" : "false",
        cfg->receiver_port, cfg->control_port);
}

static void config_json(Config *cfg, char *out, size_t out_size) {
    load_config(cfg);
    snprintf(out, out_size, "{\"ok\":true,\"latency_ms\":%d,\"receiver_port\":%d,\"control_port\":%d,\"device\":\"%s\",\"format\":\"%s\",\"rate\":%d,\"channels\":%d,\"policy\":\"%s\",\"backend\":\"%s\"}",
             cfg->latency_ms, cfg->receiver_port, cfg->control_port, cfg->device, cfg->format, cfg->rate, cfg->channels, cfg->policy, cfg->backend);
}

static void restart_receiver(void) {
    pid_t pid = read_pid(RECEIVER_PID_FILE);
    if (process_alive(pid)) kill(pid, SIGTERM);
}

static void http_reply(int client, int code, const char *reason, const char *json) {
    char header[512];
    int n = snprintf(header, sizeof(header),
        "HTTP/1.1 %d %s\r\nContent-Type: application/json; charset=utf-8\r\n"
        "Content-Length: %zu\r\nConnection: close\r\nCache-Control: no-store\r\n"
        "Access-Control-Allow-Origin: *\r\n\r\n", code, reason, strlen(json));
    send(client, header, n, 0);
    send(client, json, strlen(json), 0);
}

static int extract_latency(const char *body) {
    const char *p = strstr(body, "latency_ms");
    if (!p) return -1;
    p += strlen("latency_ms");
    while (*p && (*p == ' ' || *p == '\t' || *p == '"')) p++;
    if (*p == '=' || *p == ':') p++;
    while (*p == ' ' || *p == '"') p++;
    if (!isdigit((unsigned char)*p)) return -1;
    return atoi(p);
}

static int extract_param(const char *body, const char *key, char *out, size_t out_size) {
    if (!out_size) return 0;
    out[0] = 0;
    const char *p = strstr(body, key);
    if (!p) return 0;
    p += strlen(key);
    while (*p && (*p == ' ' || *p == '\t' || *p == '"')) p++;
    if (*p == '=' || *p == ':') p++;
    while (*p == ' ' || *p == '"') p++;
    size_t n = 0;
    while (*p && *p != '&' && *p != '"' && !isspace((unsigned char)*p) && n + 1 < out_size) {
        char c = *p++;
        if (!(isalnum((unsigned char)c) || c == ':' || c == ',' || c == '.' || c == '_' || c == '-')) return 0;
        out[n++] = c;
    }
    out[n] = 0;
    return n > 0;
}

static void handle_client(int client) {
    char request[8192];
    size_t used = 0;
    char *header_end = NULL;
    while (used + 1 < sizeof(request)) {
        ssize_t n = recv(client, request + used, sizeof(request) - 1 - used, 0);
        if (n <= 0) break;
        used += (size_t)n;
        request[used] = 0;
        header_end = strstr(request, "\r\n\r\n");
        if (header_end) break;
    }
    if (!header_end) {
        http_reply(client, 400, "Bad Request", "{\"ok\":false,\"error\":\"incomplete HTTP request\"}");
        return;
    }
    size_t header_len = (size_t)(header_end - request) + 4;
    size_t content_length = 0;
    char *cl = strcasestr(request, "Content-Length:");
    if (cl && cl < header_end) content_length = (size_t)strtoul(cl + 15, NULL, 10);
    if (content_length > sizeof(request) - 2) content_length = sizeof(request) - 2;
    while (used < header_len + content_length && used + 1 < sizeof(request)) {
        ssize_t n = recv(client, request + used, sizeof(request) - 1 - used, 0);
        if (n <= 0) break;
        used += (size_t)n;
        request[used] = 0;
    }
    char method[16] = "", path[256] = "";
    sscanf(request, "%15s %255s", method, path);
    char *query = strchr(path, '?');
    if (query) *query = 0;
    char *body = request + header_len;
    Config cfg;
    char json[2048];
    if (!strcmp(method, "OPTIONS")) {
        http_reply(client, 204, "No Content", "{}");
    } else if (!strcmp(method, "GET") && (!strcmp(path, "/api/status") || !strcmp(path, "/status") || !strcmp(path, "/"))) {
        status_json(&cfg, json, sizeof(json));
        http_reply(client, 200, "OK", json);
    } else if (!strcmp(method, "GET") && (!strcmp(path, "/api/config") || !strcmp(path, "/config"))) {
        config_json(&cfg, json, sizeof(json));
        http_reply(client, 200, "OK", json);
    } else if (!strcmp(method, "POST") && (!strcmp(path, "/api/config") || !strcmp(path, "/config"))) {
        load_config(&cfg);
        int latency = extract_latency(body);
        if (strstr(body, "latency_ms") && (latency < 100 || latency > 3000)) {
            http_reply(client, 400, "Bad Request", "{\"ok\":false,\"error\":\"latency_ms must be 100..3000\"}");
            return;
        }
        if (latency >= 100 && latency <= 3000) cfg.latency_ms = latency;
        char requested_device[96];
        if (extract_param(body, "device", requested_device, sizeof(requested_device))) {
            strncpy(cfg.device, requested_device, sizeof(cfg.device) - 1);
            cfg.device[sizeof(cfg.device) - 1] = 0;
        }
        char requested[64];
        if (extract_param(body, "format", requested, sizeof(requested))) {
            if (strcmp(requested, "auto") && strcmp(requested, "S16_LE") && strcmp(requested, "S24_LE") &&
                strcmp(requested, "S24_3LE") && strcmp(requested, "S32_LE") && strcmp(requested, "S32_BE")) {
                http_reply(client, 400, "Bad Request", "{\"ok\":false,\"error\":\"unsupported forced format\"}");
                return;
            }
            strncpy(cfg.format, requested, sizeof(cfg.format) - 1);
            cfg.format[sizeof(cfg.format) - 1] = 0;
        }
        if (extract_param(body, "rate", requested, sizeof(requested))) {
            int rv = atoi(requested);
            if (strcmp(requested, "auto") && (rv < 8000 || rv > 384000)) {
                http_reply(client, 400, "Bad Request", "{\"ok\":false,\"error\":\"rate must be auto or 8000..384000\"}");
                return;
            }
            cfg.rate = strcmp(requested, "auto") ? rv : 0;
        }
        if (extract_param(body, "channels", requested, sizeof(requested))) {
            int cv = atoi(requested);
            if (strcmp(requested, "auto") && (cv < 1 || cv > 8)) {
                http_reply(client, 400, "Bad Request", "{\"ok\":false,\"error\":\"channels must be auto or 1..8\"}");
                return;
            }
            cfg.channels = strcmp(requested, "auto") ? cv : 0;
        }
        if (extract_param(body, "policy", requested, sizeof(requested))) {
            if (strcmp(requested, "source") && strcmp(requested, "max")) {
                http_reply(client, 400, "Bad Request", "{\"ok\":false,\"error\":\"policy must be source or max\"}");
                return;
            }
            strncpy(cfg.policy, requested, sizeof(cfg.policy) - 1);
            cfg.policy[sizeof(cfg.policy) - 1] = 0;
        }
        if (extract_param(body, "backend", requested, sizeof(requested))) {
            if (strcmp(requested, "android") && strcmp(requested, "alsa")) {
                http_reply(client, 400, "Bad Request", "{\"ok\":false,\"error\":\"backend must be android or alsa\"}");
                return;
            }
            strncpy(cfg.backend, requested, sizeof(cfg.backend) - 1);
            cfg.backend[sizeof(cfg.backend) - 1] = 0;
            if (!strcmp(cfg.backend, "android")) system("settings put secure usb_audio_automatic_routing_disabled 0");
            else system("settings put secure usb_audio_automatic_routing_disabled 1");
        }
        save_config(&cfg);
        log_line("config updated: latency_ms=%d device=%s format=%s rate=%d channels=%d policy=%s backend=%s; restarting receiver", cfg.latency_ms, cfg.device, cfg.format, cfg.rate, cfg.channels, cfg.policy, cfg.backend);
        restart_receiver();
        config_json(&cfg, json, sizeof(json));
        http_reply(client, 200, "OK", json);
    } else if (!strcmp(method, "POST") && !strcmp(path, "/api/restart")) {
        restart_receiver();
        http_reply(client, 200, "OK", "{\"ok\":true,\"restart_scheduled\":true}");
    } else {
        http_reply(client, 404, "Not Found", "{\"ok\":false,\"error\":\"not found\"}");
    }
}

static int run_server(Config *cfg) {
    int server = socket(AF_INET, SOCK_STREAM, 0);
    if (server < 0) return -1;
    int yes = 1;
    setsockopt(server, SOL_SOCKET, SO_REUSEADDR, &yes, sizeof(yes));
    struct sockaddr_in addr;
    memset(&addr, 0, sizeof(addr));
    addr.sin_family = AF_INET;
    addr.sin_addr.s_addr = htonl(INADDR_ANY);
    addr.sin_port = htons((uint16_t)cfg->control_port);
    if (bind(server, (struct sockaddr *)&addr, sizeof(addr)) != 0) {
        log_line("bind TCP %d failed: %s", cfg->control_port, strerror(errno));
        close(server);
        return -1;
    }
    listen(server, 8);
    log_line("Link3 Audio Agent %s listening on TCP %d (receiver UDP %d, latency %d ms)", VERSION, cfg->control_port, cfg->receiver_port, cfg->latency_ms);
    while (keep_running) {
        int client = accept(server, NULL, NULL);
        if (client < 0) {
            if (errno == EINTR) {
                if (!keep_running) break;
                continue;
            }
            usleep(100000);
            continue;
        }
        struct timeval tv = { 2, 0 };
        setsockopt(client, SOL_SOCKET, SO_RCVTIMEO, &tv, sizeof(tv));
        setsockopt(client, SOL_SOCKET, SO_SNDTIMEO, &tv, sizeof(tv));
        handle_client(client);
        close(client);
    }
    close(server);
    return 0;
}

// LAN discovery: a Windows controller broadcasts LINK3_DISCOVER to UDP 4012
// and receives this small unauthenticated identity reply. No hotspot or ADB is
// involved; only the device's current LAN address is needed.
static void discovery_loop(void) {
    signal(SIGTERM, SIG_DFL);
    signal(SIGINT, SIG_DFL);
    write_pid(DISCOVERY_PID_FILE, getpid());
    int sock = socket(AF_INET, SOCK_DGRAM, 0);
    if (sock < 0) _exit(1);
    int yes = 1;
    setsockopt(sock, SOL_SOCKET, SO_REUSEADDR, &yes, sizeof(yes));
    setsockopt(sock, SOL_SOCKET, SO_BROADCAST, &yes, sizeof(yes));
    struct sockaddr_in addr;
    memset(&addr, 0, sizeof(addr));
    addr.sin_family = AF_INET;
    addr.sin_addr.s_addr = htonl(INADDR_ANY);
    addr.sin_port = htons(DISCOVERY_PORT);
    if (bind(sock, (struct sockaddr *)&addr, sizeof(addr)) != 0) _exit(1);
    for (;;) {
        char request[512];
        struct sockaddr_in from;
        socklen_t fromlen = sizeof(from);
        ssize_t n = recvfrom(sock, request, sizeof(request) - 1, 0, (struct sockaddr *)&from, &fromlen);
        if (n <= 0) continue;
        request[n] = 0;
        if (strncmp(request, "LINK3_DISCOVER", 14) != 0) continue;
        Config cfg;
        load_config(&cfg);
        char reply[512];
        snprintf(reply, sizeof(reply),
            "{\"service\":\"link3-audio-bridge\",\"version\":\"%s\",\"control_port\":%d,\"receiver_port\":%d,\"name\":\"Android Root Module\"}",
            VERSION, cfg.control_port, cfg.receiver_port);
        sendto(sock, reply, strlen(reply), 0, (struct sockaddr *)&from, fromlen);
    }
}

static int status_once(void) {
    Config cfg;
    char json[2048];
    status_json(&cfg, json, sizeof(json));
    puts(json);
    return 0;
}

int main(int argc, char **argv) {
    if (argc > 1 && !strcmp(argv[1], "--supervisor")) {
        supervisor_loop();
        return 0;
    }
    if (argc > 1 && !strcmp(argv[1], "--status")) return status_once();
    mkdir(DATA_DIR, 0700);
    Config cfg;
    load_config(&cfg);
    if (access(CONFIG_FILE, F_OK) != 0) save_config(&cfg);
    signal(SIGPIPE, SIG_IGN);
    struct sigaction action;
    memset(&action, 0, sizeof(action));
    action.sa_handler = on_term;
    sigemptyset(&action.sa_mask);
    action.sa_flags = 0; /* interrupt accept() instead of restarting it */
    sigaction(SIGTERM, &action, NULL);
    sigaction(SIGINT, &action, NULL);
    write_pid(AGENT_PID_FILE, getpid());
    pid_t supervisor = fork();
    if (supervisor == 0) {
        supervisor_loop();
        _exit(0);
    }
    if (supervisor < 0) {
        log_line("fork supervisor failed: %s", strerror(errno));
        return 1;
    }
    pid_t discovery = fork();
    if (discovery == 0) discovery_loop();
    int rc = run_server(&cfg);
    pid_t child = read_pid(SUPERVISOR_PID_FILE);
    if (process_alive(child)) kill(child, SIGTERM);
    pid_t receiver = read_pid(RECEIVER_PID_FILE);
    if (process_alive(receiver)) kill(receiver, SIGTERM);
    pid_t discoveryPid = read_pid(DISCOVERY_PID_FILE);
    if (process_alive(discoveryPid)) kill(discoveryPid, SIGTERM);
    write_pid(AGENT_PID_FILE, 0);
    return rc == 0 ? 0 : 1;
}
