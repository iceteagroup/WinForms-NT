// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

import android.accessibilityservice.AccessibilityServiceInfo;
import android.app.UiAutomation;
import android.graphics.Rect;
import android.os.Bundle;
import android.view.accessibility.AccessibilityEvent;
import android.view.accessibility.AccessibilityNodeInfo;
import java.util.ArrayList;
import java.util.List;

/**
 * An out-of-process accessibility client for the Android backend (tools/android-a11y/run.sh): it connects to the
 * accessibility framework the way `uiautomator dump` does (as the shell user, through the UiAutomation of
 * uiautomator.jar), reads the virtual view hierarchy of the WinForms view of samples/Gallery.Android and performs
 * accessibility actions on it, as TalkBack or Switch Access would. Prints one line per check, "OK|..." or "FAIL|...",
 * and "DONE" when every check passed.
 */
public final class A11yProbe {
    private static UiAutomation ua;
    private static final List<String> events = new ArrayList<>();
    private static int failures;

    public static void main(String[] args) throws Exception {
        Class<?> w = Class.forName("com.android.uiautomator.core.UiAutomationShellWrapper");
        Object wrapper = w.getDeclaredConstructor().newInstance();
        w.getMethod("connect").invoke(wrapper);
        try {
            ua = (UiAutomation) w.getMethod("getUiAutomation").invoke(wrapper);
            AccessibilityServiceInfo info = ua.getServiceInfo();
            info.flags |= AccessibilityServiceInfo.FLAG_INCLUDE_NOT_IMPORTANT_VIEWS | AccessibilityServiceInfo.FLAG_REPORT_VIEW_IDS
                | AccessibilityServiceInfo.FLAG_RETRIEVE_INTERACTIVE_WINDOWS;
            info.eventTypes = AccessibilityEvent.TYPES_ALL_MASK;
            ua.setServiceInfo(info);
            try {
                ua.waitForIdle(1000, 10000);
            } catch (java.util.concurrent.TimeoutException e) {
                System.out.println("NOTE|the device did not become idle");
            }
            ua.setOnAccessibilityEventListener(e -> {
                synchronized (events) {
                    events.add(AccessibilityEvent.eventTypeToString(e.getEventType()) + " " + e.getClassName() + " " + e.getText()
                        + " " + e.getFromIndex() + "-" + e.getToIndex());
                }
            });
            run();
        } finally {
            w.getMethod("disconnect").invoke(wrapper);
        }
        System.out.println(failures == 0 ? "DONE" : "FAILED " + failures);
    }

    private static void run() throws Exception {
        AccessibilityNodeInfo hello = waitFor("Say hello", 30000);
        check(hello != null, "tree has the 'Say hello' button");
        if (hello == null) {
            dump(root(), 0);
            return;
        }

        dump(root(), 0);
        check("android.widget.Button".contentEquals(hello.getClassName()), "button class " + hello.getClassName());
        check(hello.isClickable() && hello.isEnabled(), "button clickable and enabled");
        Rect r = new Rect();
        hello.getBoundsInScreen(r);
        check(r.width() > 0 && r.height() > 0, "button bounds " + r.toShortString());

        // Accessibility focus (what a TalkBack swipe does).
        check(hello.performAction(AccessibilityNodeInfo.ACTION_ACCESSIBILITY_FOCUS), "accessibility focus action");
        hello.refresh();
        check(hello.isAccessibilityFocused(), "button is accessibility focused");

        // Set the text of the name box (the empty editable text of the form).
        AccessibilityNodeInfo edit = null;
        for (AccessibilityNodeInfo n : all(root())) {
            if ("android.widget.EditText".contentEquals(n.getClassName()) && n.isEditable() && (n.getText() == null || n.getText().length() == 0)) {
                edit = n;
                break;
            }
        }
        check(edit != null, "editable name box found");
        if (edit != null) {
            Bundle b = new Bundle();
            b.putCharSequence(AccessibilityNodeInfo.ACTION_ARGUMENT_SET_TEXT_CHARSEQUENCE, "Ada");
            check(edit.performAction(AccessibilityNodeInfo.ACTION_SET_TEXT, b), "set text action");
            long end = System.currentTimeMillis() + 10000;
            do {
                Thread.sleep(300);
                edit.refresh();
            } while (System.currentTimeMillis() < end && !"Ada".contentEquals(String.valueOf(edit.getText())));
            check("Ada".contentEquals(String.valueOf(edit.getText())), "name box text is now " + edit.getText());
        }

        // Click: the button shows a message box (a new WinForms window) with the name.
        check(hello.performAction(AccessibilityNodeInfo.ACTION_CLICK), "click action");
        AccessibilityNodeInfo greeting = waitFor("Hello, Ada!", 20000);
        check(greeting != null, "message box 'Hello, Ada!' shown and readable");
        if (greeting != null) {
            dump(root(), 0);
            AccessibilityNodeInfo ok = find("OK");
            check(ok != null && ok.performAction(AccessibilityNodeInfo.ACTION_CLICK), "click OK of the message box");
            long end = System.currentTimeMillis() + 20000;
            while (System.currentTimeMillis() < end && find("Hello, Ada!") != null) {
                Thread.sleep(300);
            }
            check(find("Hello, Ada!") == null, "message box closed");
        }

        // Scrolling: the scrollable panel of the form scrolls forward.
        AccessibilityNodeInfo scroll = null;
        for (AccessibilityNodeInfo n : all(root())) {
            if (n.isScrollable() && "android.widget.ScrollView".contentEquals(n.getClassName())) {
                scroll = n;
                break;
            }
        }
        check(scroll != null, "scrollable container found");
        if (scroll != null) {
            AccessibilityNodeInfo first = find("Say hello");
            Rect before = new Rect();
            first.getBoundsInParent(before);
            check(scroll.performAction(AccessibilityNodeInfo.ACTION_SCROLL_FORWARD), "scroll forward action");
            Rect after = new Rect();
            long end = System.currentTimeMillis() + 10000;
            do {
                Thread.sleep(300);
                first.refresh();
                first.getBoundsInParent(after);
            } while (System.currentTimeMillis() < end && after.top >= before.top);
            check(after.top < before.top, "content moved up: " + before.top + " -> " + after.top);
        }

        // (The events of the checks above are checked first: the text checks clear them.)
        checkEvents();
        runTextAndGrid();
    }

    private static void checkEvents() throws Exception {
        Thread.sleep(500);
        synchronized (events) {
            boolean focused = false, changed = false, clicked = false, scrolled = false;
            for (String e : events) {
                focused |= e.startsWith("TYPE_VIEW_ACCESSIBILITY_FOCUSED");
                changed |= e.startsWith("TYPE_WINDOW_CONTENT_CHANGED");
                clicked |= e.startsWith("TYPE_VIEW_CLICKED");
                scrolled |= e.startsWith("TYPE_VIEW_SCROLLED");
            }
            check(focused, "TYPE_VIEW_ACCESSIBILITY_FOCUSED event");
            check(changed, "TYPE_WINDOW_CONTENT_CHANGED event");
            check(clicked, "TYPE_VIEW_CLICKED event");
            check(scrolled, "TYPE_VIEW_SCROLLED event");
            System.out.println("EVENTS|" + events.size());
            for (int i = 0; i < Math.min(events.size(), 60); i++) {
                System.out.println("EVENT|" + events.get(i));
            }
        }
    }

    /**
     * Text traversal (TalkBack's reading by word and line with the volume keys or the reading controls), selection,
     * the grid's collection info and a combo box item selected without opening the list.
     */
    private static void runTextAndGrid() throws Exception {
        AccessibilityNodeInfo notes = null;
        for (AccessibilityNodeInfo n : all(root())) {
            if (n.getText() != null && n.getText().toString().startsWith("Notes (multiline)")) {
                notes = n;
                break;
            }
        }
        check(notes != null, "multi-line notes box found");
        if (notes != null) {
            int g = notes.getMovementGranularities();
            check((g & AccessibilityNodeInfo.MOVEMENT_GRANULARITY_WORD) != 0 && (g & AccessibilityNodeInfo.MOVEMENT_GRANULARITY_LINE) != 0
                && (g & AccessibilityNodeInfo.MOVEMENT_GRANULARITY_CHARACTER) != 0 && (g & AccessibilityNodeInfo.MOVEMENT_GRANULARITY_PARAGRAPH) != 0,
                "movement granularities " + g);
            check(notes.isMultiLine(), "notes box is multi-line");
            Bundle sel = new Bundle();
            sel.putInt(AccessibilityNodeInfo.ACTION_ARGUMENT_SELECTION_START_INT, 0);
            sel.putInt(AccessibilityNodeInfo.ACTION_ARGUMENT_SELECTION_END_INT, 0);
            check(notes.performAction(AccessibilityNodeInfo.ACTION_SET_SELECTION, sel), "set selection action (caret at 0)");
            long end = System.currentTimeMillis() + 10000;
            do {
                Thread.sleep(300);
                notes.refresh();
            } while (System.currentTimeMillis() < end && notes.getTextSelectionStart() != 0);
            check(notes.getTextSelectionStart() == 0 && notes.getTextSelectionEnd() == 0, "caret at 0: " + notes.getTextSelectionStart());

            synchronized (events) {
                events.clear();
            }
            String[] expected = { "0-5", "6-7", "7-34", "33-34" };
            int[] granularities = { AccessibilityNodeInfo.MOVEMENT_GRANULARITY_WORD, AccessibilityNodeInfo.MOVEMENT_GRANULARITY_WORD,
                AccessibilityNodeInfo.MOVEMENT_GRANULARITY_LINE, AccessibilityNodeInfo.MOVEMENT_GRANULARITY_WORD };
            int[] actions = { AccessibilityNodeInfo.ACTION_NEXT_AT_MOVEMENT_GRANULARITY, AccessibilityNodeInfo.ACTION_NEXT_AT_MOVEMENT_GRANULARITY,
                AccessibilityNodeInfo.ACTION_NEXT_AT_MOVEMENT_GRANULARITY, AccessibilityNodeInfo.ACTION_PREVIOUS_AT_MOVEMENT_GRANULARITY };
            for (int i = 0; i < expected.length; i++) {
                Bundle b = new Bundle();
                b.putInt(AccessibilityNodeInfo.ACTION_ARGUMENT_MOVEMENT_GRANULARITY_INT, granularities[i]);
                b.putBoolean(AccessibilityNodeInfo.ACTION_ARGUMENT_EXTEND_SELECTION_BOOLEAN, false);
                check(notes.performAction(actions[i], b), "traversal action " + i);
                String traversed = waitForEvent("TYPE_VIEW_TEXT_TRAVERSED_AT_MOVEMENT_GRANULARITY", i + 1, 5000);
                check(traversed != null && traversed.endsWith(" " + expected[i]), "traversed " + expected[i] + ": " + traversed);
                Thread.sleep(400);
            }
            end = System.currentTimeMillis() + 10000;
            do {
                Thread.sleep(300);
                notes.refresh();
            } while (System.currentTimeMillis() < end && notes.getTextSelectionStart() != 33);
            check(notes.getTextSelectionStart() == 33, "the caret followed the traversal: " + notes.getTextSelectionStart());
            check(waitForEvent("TYPE_VIEW_TEXT_SELECTION_CHANGED", 1, 5000) != null, "TYPE_VIEW_TEXT_SELECTION_CHANGED event");
        }

        // The grid: a GridView with its rows and columns; the cells have their row and column.
        AccessibilityNodeInfo grid = null;
        for (AccessibilityNodeInfo n : all(root())) {
            if ("android.widget.GridView".contentEquals(n.getClassName()) && n.getCollectionInfo() != null) {
                grid = n;
                break;
            }
        }
        check(grid != null, "grid found");
        if (grid != null) {
            AccessibilityNodeInfo.CollectionInfo ci = grid.getCollectionInfo();
            check(ci.getRowCount() == 3 && ci.getColumnCount() == 2, "grid collection " + ci.getRowCount() + "x" + ci.getColumnCount());
            AccessibilityNodeInfo grace = null;
            int headings = 0;
            for (AccessibilityNodeInfo n : all(grid)) {
                AccessibilityNodeInfo.CollectionItemInfo item = n.getCollectionItemInfo();
                if (item == null) {
                    continue;
                }
                if (item.isHeading()) {
                    headings++;
                } else if (item.getRowIndex() == 1 && item.getColumnIndex() == 0) {
                    grace = n;
                }
            }
            check(headings >= 2, "column headers are headings: " + headings);
            String label = grace == null ? null : grace.getText() + " " + grace.getContentDescription();
            check(grace != null && label.contains("Grace"), "cell (1, 0) reads " + label);
        }

        // The combo box: its items, one selected without opening the list.
        AccessibilityNodeInfo london = null;
        for (AccessibilityNodeInfo n : all(root())) {
            if (n.getText() != null && "London".contentEquals(n.getText()) && n.getCollectionItemInfo() != null) {
                london = n;
                break;
            }
        }
        check(london != null, "combo box item 'London' found");
        if (london != null) {
            check(london.performAction(AccessibilityNodeInfo.ACTION_SELECT), "select action on the combo item");
            AccessibilityNodeInfo edit = null;
            long end = System.currentTimeMillis() + 10000;
            while (System.currentTimeMillis() < end && edit == null) {
                Thread.sleep(300);
                for (AccessibilityNodeInfo n : all(root())) {
                    if ("android.widget.EditText".contentEquals(n.getClassName()) && n.getText() != null && "London".contentEquals(n.getText())) {
                        edit = n;
                        break;
                    }
                }
            }
            check(edit != null, "the combo box edit field reads London");
        }
    }

    /** Waits for the n-th event of a type (since the last clear); returns its line. */
    private static String waitForEvent(String type, int n, long timeout) throws InterruptedException {
        long end = System.currentTimeMillis() + timeout;
        while (System.currentTimeMillis() < end) {
            synchronized (events) {
                int seen = 0;
                for (String e : events) {
                    if (e.startsWith(type) && ++seen == n) {
                        return e;
                    }
                }
            }
            Thread.sleep(100);
        }
        return null;
    }

    /** The root of the application window (the active window, else the first application window). */
    private static AccessibilityNodeInfo root() {
        AccessibilityNodeInfo active = ua.getRootInActiveWindow();
        if (active != null) {
            return active;
        }
        for (android.view.accessibility.AccessibilityWindowInfo window : ua.getWindows()) {
            if (window.getType() == android.view.accessibility.AccessibilityWindowInfo.TYPE_APPLICATION && window.getRoot() != null) {
                return window.getRoot();
            }
        }
        return null;
    }

    private static void check(boolean ok, String what) {
        if (!ok) {
            failures++;
        }
        System.out.println((ok ? "OK|" : "FAIL|") + what);
    }

    private static AccessibilityNodeInfo waitFor(String text, long timeout) throws InterruptedException {
        long end = System.currentTimeMillis() + timeout;
        while (System.currentTimeMillis() < end) {
            AccessibilityNodeInfo n = find(text);
            if (n != null) {
                return n;
            }
            Thread.sleep(300);
        }
        return null;
    }

    private static AccessibilityNodeInfo find(String text) {
        for (AccessibilityNodeInfo n : all(root())) {
            if (n.getText() != null && n.getText().toString().contains(text)) {
                return n;
            }
        }
        return null;
    }

    private static List<AccessibilityNodeInfo> all(AccessibilityNodeInfo root) {
        List<AccessibilityNodeInfo> list = new ArrayList<>();
        if (root != null) {
            collect(root, list, 0);
        }
        return list;
    }

    private static void collect(AccessibilityNodeInfo n, List<AccessibilityNodeInfo> list, int depth) {
        list.add(n);
        for (int i = 0; i < n.getChildCount() && depth < 40; i++) {
            AccessibilityNodeInfo c = n.getChild(i);
            if (c != null) {
                collect(c, list, depth + 1);
            }
        }
    }

    private static void dump(AccessibilityNodeInfo n, int depth) {
        if (n == null) {
            return;
        }
        Rect r = new Rect();
        n.getBoundsInScreen(r);
        StringBuilder s = new StringBuilder("NODE|");
        for (int i = 0; i < depth; i++) {
            s.append("  ");
        }
        s.append(n.getClassName()).append(" text=").append(n.getText()).append(" desc=").append(n.getContentDescription())
            .append(" id=").append(n.getViewIdResourceName()).append(" ").append(r.toShortString());
        if (n.isCheckable()) {
            s.append(" checked=").append(n.isChecked());
        }
        if (n.isClickable()) {
            s.append(" clickable");
        }
        if (n.isScrollable()) {
            s.append(" scrollable");
        }
        if (n.isFocused()) {
            s.append(" focused");
        }
        if (n.getRangeInfo() != null) {
            s.append(" range=").append(n.getRangeInfo().getCurrent());
        }
        System.out.println(s);
        for (int i = 0; i < n.getChildCount() && depth < 40; i++) {
            dump(n.getChild(i), depth + 1);
        }
    }
}
