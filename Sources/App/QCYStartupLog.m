#import "QCYStartupLog.h"

#include <limits.h>
#include <stdio.h>
#include <stdlib.h>
#include <sys/stat.h>
#include <sys/time.h>
#include <time.h>
#include <unistd.h>

static const char *QCYStartupLogFilePath(void) {
    static char logPath[PATH_MAX];
    static int initialized = 0;
    if (!initialized) {
        const char *home = getenv("HOME");
        if (home == NULL || home[0] == '\0') {
            home = "/var/mobile";
        }
        char docsDir[PATH_MAX];
        snprintf(docsDir, sizeof(docsDir), "%s/Documents", home);
        mkdir(docsDir, 0755);
        snprintf(logPath, sizeof(logPath), "%s/startup-trace.log", docsDir);
        initialized = 1;
    }
    return logPath;
}

static void QCYWriteStartupLine(const char *mode, const char *msg) {
    FILE *f = fopen(QCYStartupLogFilePath(), mode);
    if (!f) {
        return;
    }

    struct timeval tv;
    gettimeofday(&tv, NULL);
    struct tm tmNow;
    localtime_r(&tv.tv_sec, &tmNow);
    int millis = (int)(tv.tv_usec / 1000);

    fprintf(f, "[%02d:%02d:%02d.%03d] %s\n",
            tmNow.tm_hour, tmNow.tm_min, tmNow.tm_sec, millis,
            msg ? msg : "(null)");
    fflush(f);
    fsync(fileno(f));
    fclose(f);
}

void QCYStartupLogReset(void) {
    char header[256];
    snprintf(header, sizeof(header), "QCYOS7 0.6.0 startup trace (pid=%d)", (int)getpid());
    QCYWriteStartupLine("w", header);
}

void QCYStartupLog(const char *msg) {
    QCYWriteStartupLine("a", msg);
}

void QCYStartupLogNSString(NSString *msg) {
    if (!msg) {
        QCYStartupLog("(nil)");
        return;
    }
    QCYStartupLog([msg UTF8String]);
}

static void QCYUncaughtExceptionHandler(NSException *exception) {
    @autoreleasepool {
        NSString *line = [NSString stringWithFormat:@"UNCAUGHT EXCEPTION: %@ | reason=%@ | stack=%@",
                          exception.name, exception.reason, exception.callStackSymbols];
        QCYStartupLogNSString(line);
    }
}

void QCYInstallStartupExceptionHandler(void) {
    NSSetUncaughtExceptionHandler(&QCYUncaughtExceptionHandler);
}
