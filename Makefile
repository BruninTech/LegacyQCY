THEOS ?= $(HOME)/theos
TARGET := iphone:clang:latest:7.0
ARCHS = armv7
INSTALL_TARGET_PROCESSES =
THEOS_PLATFORM_DEB_COMPRESSION_TYPE = gzip
TARGET_CODESIGN_FLAGS = -Hsha1 -S

include $(THEOS)/makefiles/common.mk

APPLICATION_NAME = QCYOS7

QCYOS7_FILES = \
	Sources/App/main.m \
	Sources/App/QCYStartupLog.m \
	Sources/App/QCYAppDelegate.m \
	Sources/Protocol/QCYProtocolConstants.m \
	Sources/Protocol/QCYFrameCodec.m \
	Sources/Protocol/QCYModels.m \
	Sources/Protocol/QCYEQPresets.m \
	Sources/Protocol/QCYTouchControls.m \
	Sources/Protocol/QCYBackupStore.m \
	Sources/Protocol/QCYDiscoveredDevice.m \
	Sources/Protocol/QCYBLEManager.m \
	Sources/UI/QCYScannerViewController.m \
	Sources/UI/QCYPeripheralDetailViewController.m \
	Sources/UI/QCYTouchActionPickerViewController.m \
	Sources/UI/QCYLogViewController.m

QCYOS7_FRAMEWORKS = UIKit Foundation CoreGraphics CoreBluetooth
QCYOS7_CFLAGS = -fobjc-arc -Wall -Wextra

include $(THEOS_MAKE_PATH)/application.mk
