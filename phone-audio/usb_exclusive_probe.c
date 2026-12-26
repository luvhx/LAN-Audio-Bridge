#define _GNU_SOURCE
#include <errno.h>
#include <fcntl.h>
#include <stdio.h>
#include <string.h>
#include <sys/ioctl.h>
#include <unistd.h>

struct usbdevfs_setinterface { unsigned int interface, altsetting; };
struct usbdevfs_disconnect_claim { unsigned int interface, flags; char driver[256]; };
#define USBDEVFS_SETINTERFACE _IOR('U', 4, struct usbdevfs_setinterface)
#define USBDEVFS_RELEASEINTERFACE _IOR('U', 16, unsigned int)
#define USBDEVFS_GET_CAPABILITIES _IOR('U', 26, unsigned int)
#define USBDEVFS_DISCONNECT_CLAIM _IOR('U', 27, struct usbdevfs_disconnect_claim)

/* Feasibility probe: can a rooted process detach snd-usb-audio and take
 * exclusive userspace ownership of Link3's UAC streaming interface? */
int main(void) {
    int fd = open("/dev/bus/usb/001/005", O_RDWR);
    if (fd < 0) { printf("open: %s\n", strerror(errno)); return 1; }
    unsigned caps = 0;
    int r = ioctl(fd, USBDEVFS_GET_CAPABILITIES, &caps);
    printf("caps ret=%d value=0x%x\n", r, caps);

    struct usbdevfs_disconnect_claim dc;
    memset(&dc, 0, sizeof(dc));
    dc.interface = 1;
    dc.flags = 0;
    r = ioctl(fd, USBDEVFS_DISCONNECT_CLAIM, &dc);
    printf("DISCONNECT_CLAIM interface1 ret=%d errno=%d (%s) driver=%s\n",
           r, errno, strerror(errno), dc.driver);
    if (r < 0) { close(fd); return 2; }

    struct usbdevfs_setinterface si;
    memset(&si, 0, sizeof(si));
    si.interface = 1;
    si.altsetting = 1;
    errno = 0;
    r = ioctl(fd, USBDEVFS_SETINTERFACE, &si);
    printf("SETINTERFACE interface1 alt1 ret=%d errno=%d (%s)\n", r, errno, strerror(errno));
    sleep(2);
    unsigned int iface = 1;
    r = ioctl(fd, USBDEVFS_RELEASEINTERFACE, &iface);
    printf("RELEASEINTERFACE ret=%d errno=%d (%s)\n", r, errno, strerror(errno));
    close(fd);
    printf("closed userspace exclusive handle\n");
    return 0;
}
