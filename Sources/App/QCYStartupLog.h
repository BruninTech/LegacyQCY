#import <Foundation/Foundation.h>

#ifdef __cplusplus
extern "C" {
#endif

void QCYStartupLogReset(void);
void QCYStartupLog(const char *msg);
void QCYStartupLogNSString(NSString *msg);
void QCYInstallStartupExceptionHandler(void);

#ifdef __cplusplus
}
#endif
