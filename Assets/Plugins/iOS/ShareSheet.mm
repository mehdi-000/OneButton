#import <UIKit/UIKit.h>

extern UIViewController* UnityGetGLViewController(void);

// The system share sheet with a picture and a line of text. The picture is
// read from a file rather than passed as bytes: the score card is a full
// screenshot, and marshalling that across the C# boundary buys nothing.
extern "C" void CPD_ShareImage(const char* path, const char* text)
{
    NSMutableArray* items = [NSMutableArray array];
    if (text != NULL && strlen(text) > 0)
        [items addObject:[NSString stringWithUTF8String:text]];
    if (path != NULL)
    {
        UIImage* image = [UIImage imageWithContentsOfFile:[NSString stringWithUTF8String:path]];
        if (image != nil) [items addObject:image];
    }
    if (items.count == 0) return;

    UIViewController* root = UnityGetGLViewController();
    if (root == nil) return;

    UIActivityViewController* sheet =
        [[UIActivityViewController alloc] initWithActivityItems:items applicationActivities:nil];
    // iPad presents the sheet as a popover and crashes without an anchor.
    sheet.popoverPresentationController.sourceView = root.view;
    sheet.popoverPresentationController.sourceRect =
        CGRectMake(CGRectGetMidX(root.view.bounds), CGRectGetMidY(root.view.bounds), 1, 1);
    [root presentViewController:sheet animated:YES completion:nil];
}
