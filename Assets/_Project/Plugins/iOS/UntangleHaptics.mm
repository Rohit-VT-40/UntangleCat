#import <UIKit/UIKit.h>

extern "C" {
    void _Untangle_ImpactHaptic(int style) {
        dispatch_async(dispatch_get_main_queue(), ^{
            UIImpactFeedbackStyle feedbackStyle = UIImpactFeedbackStyleLight;
            if (style == 1) {
                feedbackStyle = UIImpactFeedbackStyleMedium;
            } else if (style == 2) {
                feedbackStyle = UIImpactFeedbackStyleHeavy;
            } else if (@available(iOS 13.0, *)) {
                if (style == 3) {
                    feedbackStyle = UIImpactFeedbackStyleSoft;
                } else if (style == 4) {
                    feedbackStyle = UIImpactFeedbackStyleRigid;
                }
            }
            UIImpactFeedbackGenerator* generator = [[UIImpactFeedbackGenerator alloc] initWithStyle:feedbackStyle];
            [generator prepare];
            [generator impactOccurred];
        });
    }

    void _Untangle_SelectionHaptic() {
        dispatch_async(dispatch_get_main_queue(), ^{
            UISelectionFeedbackGenerator* generator = [[UISelectionFeedbackGenerator alloc] init];
            [generator prepare];
            [generator selectionChanged];
        });
    }

    void _Untangle_NotificationHaptic(int type) {
        dispatch_async(dispatch_get_main_queue(), ^{
            UINotificationFeedbackType feedbackType = UINotificationFeedbackTypeSuccess;
            if (type == 1) {
                feedbackType = UINotificationFeedbackTypeWarning;
            } else if (type == 2) {
                feedbackType = UINotificationFeedbackTypeError;
            }
            UINotificationFeedbackGenerator* generator = [[UINotificationFeedbackGenerator alloc] init];
            [generator prepare];
            [generator notificationOccurred:feedbackType];
        });
    }
}
