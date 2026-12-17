import AppKit
import Foundation
import UserNotifications

// C ABI for CatToolBox.Mac.Platform.MacNotificationCenter.
//
// Threading: cat_notify_start and cat_notify_show may be called from any thread.
// They hop to the main thread before touching UNUserNotificationCenter (main-thread confined).
// The click and authorization callbacks may themselves arrive on any thread; callers must
// synchronize. The UTF-8 identifier pointer is valid only for the duration of the click callback.
//
// Failure: cat_notify_start returns non-zero and does not touch UserNotifications when this
// process has no bundle identifier — UNUserNotificationCenter.current() raises NSException then.
// cat_notify_show returns 0 once a request has been submitted. A missing or unreadable image
// is dropped and the banner is still submitted. A null id, title, or body returns non-zero.

public typealias ClickFn = @convention(c) (UnsafePointer<CChar>?) -> Void
public typealias AuthFn = @convention(c) (Int32) -> Void

private final class CallbackBox: @unchecked Sendable {
    private let lock = NSLock()
    private var onClick: ClickFn?
    private var onAuthorization: AuthFn?

    func set(onClick: ClickFn?, onAuthorization: AuthFn?) {
        lock.lock()
        self.onClick = onClick
        self.onAuthorization = onAuthorization
        lock.unlock()
    }

    func click(identifier: String) {
        let fn = locked { onClick }
        guard let fn else { return }
        identifier.withCString { fn($0) }
    }

    func authorization(granted: Bool) {
        let fn = locked { onAuthorization }
        fn?(granted ? 1 : 0)
    }

    private func locked<T>(_ body: () -> T) -> T {
        lock.lock()
        defer { lock.unlock() }
        return body()
    }
}

private let callbacks = CallbackBox()

private final class CatNotifyDelegate: NSObject, UNUserNotificationCenterDelegate {
    static let shared = CatNotifyDelegate()

    // Foreground delivery: a frontmost app otherwise swallows the banner.
    func userNotificationCenter(
        _ center: UNUserNotificationCenter,
        willPresent notification: UNNotification,
        withCompletionHandler completionHandler: @escaping (UNNotificationPresentationOptions) -> Void
    ) {
        completionHandler([.banner, .list, .sound])
    }

    // Click path. The completion handler must run even if the managed callback is absent.
    func userNotificationCenter(
        _ center: UNUserNotificationCenter,
        didReceive response: UNNotificationResponse,
        withCompletionHandler completionHandler: @escaping () -> Void
    ) {
        callbacks.click(identifier: response.notification.request.identifier)
        completionHandler()
    }
}

// Sync when already on the main thread. Otherwise schedule and return: a blocking hop deadlocks
// when the main thread is waiting on this call and the run loop is not yet spinning. The host
// pumps the main CFRunLoop so the scheduled work and the authorization panel can run.
private func onMain(_ body: @escaping () -> Void) {
    if Thread.isMainThread {
        body()
    } else {
        DispatchQueue.main.async(execute: body)
    }
}

@_cdecl("cat_notify_start")
public func cat_notify_start(
    _ onClick: ClickFn?,
    _ onAuthorization: AuthFn?
) -> Int32 {
    // An unbundled process (dotnet run, a bare apphost) has no bundle id. Stop before
    // UNUserNotificationCenter, which throws NSException in that case.
    guard Bundle.main.bundleIdentifier != nil else { return 1 }

    callbacks.set(onClick: onClick, onAuthorization: onAuthorization)

    onMain {
        // The host app (Avalonia) owns NSApplication and its activation policy; this only makes sure it exists.
        // macOS asks for the permission itself (a notification from Notification Center), once per app.
        _ = NSApplication.shared

        let center = UNUserNotificationCenter.current()
        center.delegate = CatNotifyDelegate.shared
        center.requestAuthorization(options: [.alert, .sound]) { granted, _ in
            // This block is not confined to the main thread.
            callbacks.authorization(granted: granted)
        }
    }
    return 0
}

@_cdecl("cat_notify_show")
public func cat_notify_show(
    _ id: UnsafePointer<CChar>?,
    _ title: UnsafePointer<CChar>?,
    _ body: UnsafePointer<CChar>?,
    _ imagePath: UnsafePointer<CChar>?
) -> Int32 {
    guard let id, let title, let body else { return 1 }
    let idStr = String(cString: id)
    let titleStr = String(cString: title)
    let bodyStr = String(cString: body)
    let image = imagePath.map { String(cString: $0) }

    guard Bundle.main.bundleIdentifier != nil else { return 1 }

    onMain {
        let content = UNMutableNotificationContent()
        content.title = titleStr
        content.body = bodyStr
        content.sound = .default
        if let image, !image.isEmpty {
            content.attachments = copiedAttachment(from: image)
        }

        let request = UNNotificationRequest(identifier: idStr, content: content, trigger: nil)
        // Submitted. The system calls back on an arbitrary queue; a failure there
        // (for example, permission denied) does not change the enqueue result.
        UNUserNotificationCenter.current().add(request)
    }
    return 0
}

// UserNotifications moves (does not copy) the attachment file. Copy first so the caller's
// image stays put. Any failure yields an empty list and the banner is shown without a picture.
private func copiedAttachment(from path: String) -> [UNNotificationAttachment] {
    let source = URL(fileURLWithPath: path)
    let ext = source.pathExtension
    let dest = URL(fileURLWithPath: NSTemporaryDirectory(), isDirectory: true)
        .appendingPathComponent(UUID().uuidString + (ext.isEmpty ? "" : "." + ext))
    do {
        try FileManager.default.copyItem(at: source, to: dest)
        return [try UNNotificationAttachment(identifier: "image", url: dest, options: nil)]
    } catch {
        try? FileManager.default.removeItem(at: dest)
        return []
    }
}
