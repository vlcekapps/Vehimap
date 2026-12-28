// SPDX-License-Identifier: GPL-3.0-or-later
using OpenQA.Selenium;
using OpenQA.Selenium.Interactions;
using OpenQA.Selenium.Appium;
using OpenQA.Selenium.Appium.Windows;
using System.Runtime.InteropServices;
using System.Xml.Linq;

namespace Vehimap.Tests.UI;

internal sealed class DesktopAppiumTestSession : IDisposable
{
    private const uint ClipboardUnicodeTextFormat = 13;
    private const uint GlobalMemoryMoveable = 0x0002;
    private const uint GlobalMemoryZeroInit = 0x0040;
    private const string NativeWindowHandleAttribute = "NativeWindowHandle";
    private const string NameAttribute = "Name";
    private const string WindowsKeysCommand = "vehimapWindowsKeys";

    private readonly WindowsDriver _driver;
    private readonly string? _temporaryAppRoot;
    private readonly bool _isolatedLaunchOnly;
    private readonly bool _usesNovaWindows;
    private readonly string _appProcessName;
    private string? _windowAutomationId;

    private DesktopAppiumTestSession(WindowsDriver driver, string? temporaryAppRoot, DesktopUiTestConfiguration configuration)
    {
        _driver = driver;
        _temporaryAppRoot = temporaryAppRoot;
        _isolatedLaunchOnly = configuration.IsolatedLaunchOnly;
        _usesNovaWindows = configuration.UsesNovaWindows;
        _appProcessName = Path.GetFileNameWithoutExtension(configuration.AppPath);
        if (!_usesNovaWindows)
        {
            _driver.RegisterCustomDriverCommand(WindowsKeysCommand, "POST", "/session/{sessionId}/keys");
        }
    }

    public string? TemporaryDataPath =>
        string.IsNullOrWhiteSpace(_temporaryAppRoot)
            ? null
            : Path.Combine(_temporaryAppRoot, "data");

    public static bool TryStart(out DesktopAppiumTestSession? session, out string reason, bool requireIsolation = false,
        bool damagedDatabase = false)
    {
        session = null;
        if (!DesktopUiTestConfiguration.TryCreate(out var configuration, out reason))
        {
            if (DesktopUiTestConfiguration.RequireAvailability)
            {
                throw new InvalidOperationException(reason);
            }

            return false;
        }

        try
        {
            if (requireIsolation || damagedDatabase) configuration = configuration with { IsolatedLaunchOnly = true };
            var isolatedLaunch = CreateIsolatedLaunchCopy(configuration.AppPath, damagedDatabase);
            var driver = CreateDriver(configuration, isolatedLaunch);
            driver.Manage().Timeouts().ImplicitWait = TimeSpan.FromSeconds(1);
            session = new DesktopAppiumTestSession(driver, isolatedLaunch.RootPath, configuration);
            session.WaitForElementByAccessibilityId("VehicleListBox");
            return true;
        }
        catch (Exception ex)
        {
            reason = ex.Message;
            session?.Dispose();
            session = null;
            if (DesktopUiTestConfiguration.RequireAvailability)
            {
                throw new InvalidOperationException("Appium UI session se nepodařilo spustit.", ex);
            }

            return false;
        }
    }

    public IWebElement WaitForElementByAccessibilityId(string automationId, int timeoutSeconds = 12)
    {
        try
        {
            return WaitUntil(
                () => _driver.FindElement(AccessibilityLocator(automationId)),
                timeoutSeconds);
        }
        catch (TimeoutException)
        {
            CaptureDiagnostics($"Element not found: {automationId}");
            throw;
        }
    }

    public void ClickByAccessibilityId(string automationId, int timeoutSeconds = 12)
    {
        WaitForElementByAccessibilityId(automationId, timeoutSeconds).Click();
    }

    public IWebElement GetSelectedListItem(string listId) =>
        WaitUntil(() => _driver.FindElement(By.XPath(
            $"{WindowScope}//*[@AutomationId='{listId}']//ListItem[@IsSelected='True' or @IsSelected='true' or @IsSelected='1']")), 12);

    public void WaitForPopulatedListFocus(string listId)
    {
        // Windows can expose focus on the list or its selected row, which has no AutomationId.
        var list = WaitForElementByAccessibilityId(listId);
        var row = GetSelectedListItem(listId);
        WaitUntilCondition(() => IsElementFocused(list) || IsElementFocused(row),
            $"Expected focus on {listId} or its selected item.");
    }

    public IWebElement ClickSelectedListItem(string listId)
    {
        // A pointer click focuses a row, not necessarily its list. Keep the actual UIA
        // element so a return to a different row or just the list cannot pass the test.
        var row = GetSelectedListItem(listId);
        row.Click();
        WaitForElementFocus(row);
        return row;
    }

    public void WaitForElementFocus(IWebElement element) =>
        WaitUntilCondition(() => IsElementFocused(element), "Expected keyboard focus on the same list item.");

    public void WithinWindow(string automationId)
    {
        // Scope UIA lookups only. Never activate/refocus a window to satisfy a focus assertion.
        try
        {
            WaitUntil(() => _driver.FindElement(MobileBy.AccessibilityId(automationId)), 12);
            _windowAutomationId = automationId;
        }
        catch (TimeoutException)
        {
            CaptureDiagnostics($"Window not found: {automationId}");
            throw;
        }
    }

    private string WindowScope => _windowAutomationId is null ? string.Empty : $"//*[@AutomationId='{_windowAutomationId}']";

    private By AccessibilityLocator(string automationId) => _windowAutomationId is null
        ? MobileBy.AccessibilityId(automationId)
        : By.XPath($"{WindowScope}//*[@AutomationId='{automationId}']");

    public void ClickMenuItem(string menuAutomationId, string itemAutomationId, int timeoutSeconds = 12)
    {
        ClickByAccessibilityId(menuAutomationId, timeoutSeconds);
        ClickByAccessibilityId(itemAutomationId, timeoutSeconds);
    }

    public void ClickByName(string name, int timeoutSeconds = 12)
    {
        WaitForElementByName(name, timeoutSeconds).Click();
    }

    public IWebElement WaitForElementByName(string name, int timeoutSeconds = 12)
    {
        // Selenium's By.Name is a CSS selector; Windows has a native name locator.
        return WaitUntil(
            () => _driver.FindElement("name", name),
            timeoutSeconds);
    }

    public string GetNameByAccessibilityId(string automationId, int timeoutSeconds = 12)
    {
        return WaitForElementByAccessibilityId(automationId, timeoutSeconds).GetAttribute("Name") ?? string.Empty;
    }

    public string? GetExpandCollapseStateByAccessibilityId(string automationId)
    {
        // WinAppDriver serializes this UIA pattern in PageSource but returns null
        // from GetAttribute("ExpandCollapseState"). Read the actual pattern state.
        var document = XDocument.Parse(_driver.PageSource);
        var scope = _windowAutomationId is null
            ? document.Root
            : document.Descendants().FirstOrDefault(element => (string?)element.Attribute("AutomationId") == _windowAutomationId);
        return (string?)scope?.DescendantsAndSelf()
            .FirstOrDefault(element => (string?)element.Attribute("AutomationId") == automationId)
            ?.Attribute("ExpandCollapseState");
    }

    public bool IsEnabledByAccessibilityId(string automationId, int timeoutSeconds = 12)
    {
        return WaitForElementByAccessibilityId(automationId, timeoutSeconds).Enabled;
    }

    public bool IsSelectedByAccessibilityId(string automationId, int timeoutSeconds = 12)
    {
        return WaitForElementByAccessibilityId(automationId, timeoutSeconds).Selected;
    }

    public void SendKeysByAccessibilityId(string automationId, string text, int timeoutSeconds = 12)
    {
        WaitForElementByAccessibilityId(automationId, timeoutSeconds).SendKeys(text);
    }

    public void ReplaceTextByAccessibilityId(string automationId, string text, int timeoutSeconds = 12)
    {
        var element = WaitForElementByAccessibilityId(automationId, timeoutSeconds);
        element.Click();
        ReplaceFocusedText(automationId, text, timeoutSeconds);
    }

    public void ReplaceFocusedText(string automationId, string text, int timeoutSeconds = 12)
    {
        WaitForFocusedAutomationId(timeoutSeconds, automationId);
        // WinAppDriver maps digits through the active keyboard layout (15000
        // becomes punctuation/accented letters on Czech keyboards). Paste fixture
        // text through the real editor; dedicated cursor tests still send keys.
        SetWindowsClipboardText(text);
        SendKeysToActiveElement(Keys.Control + "a");
        SendKeysToActiveElement(Keys.Control + "v");
        Thread.Sleep(150); // Allow clipboard paste before CopyText clears the clipboard for verification.
        var actual = CopyFocusedText(automationId, timeoutSeconds);
        if (!string.Equals(actual, text, StringComparison.Ordinal))
        {
            CaptureDiagnostics($"Keyboard input mismatch in {automationId}: expected '{text}', received '{actual}'");
            throw new InvalidOperationException($"Keyboard input mismatch in {automationId}: expected '{text}', received '{actual}'.");
        }
    }

    public string CopyTextByAccessibilityId(string automationId, int timeoutSeconds = 12)
    {
        var element = WaitForElementByAccessibilityId(automationId, timeoutSeconds);
        element.Click();
        return CopyFocusedText(automationId, timeoutSeconds);
    }

    private string CopyFocusedText(string automationId, int timeoutSeconds)
    {
        WaitForFocusedAutomationId(timeoutSeconds, automationId);
        SetWindowsClipboardText(string.Empty);
        SendKeysToActiveElement(Keys.Control + "a");
        SendKeysToActiveElement(Keys.Control + "c");
        Thread.Sleep(150);
        return GetWindowsClipboardText();
    }

    public void SetWindowsClipboardText(string text)
    {
        if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
        {
            return;
        }

        if (!TryOpenClipboard())
        {
            throw new InvalidOperationException("Schranku se nepodarilo otevrit pro zapis.");
        }

        var memory = IntPtr.Zero;
        try
        {
            EmptyClipboard();
            var bytes = (text.Length + 1) * sizeof(char);
            memory = GlobalAlloc(GlobalMemoryMoveable | GlobalMemoryZeroInit, (UIntPtr)bytes);
            if (memory == IntPtr.Zero)
            {
                throw new InvalidOperationException("Schranku se nepodarilo pripravit pro zapis.");
            }

            var pointer = GlobalLock(memory);
            if (pointer == IntPtr.Zero)
            {
                throw new InvalidOperationException("Schranku se nepodarilo zamknout pro zapis.");
            }

            try
            {
                var chars = text.ToCharArray();
                Marshal.Copy(chars, 0, pointer, chars.Length);
                Marshal.WriteInt16(pointer, chars.Length * sizeof(char), 0);
            }
            finally
            {
                GlobalUnlock(memory);
            }

            if (SetClipboardData(ClipboardUnicodeTextFormat, memory) == IntPtr.Zero)
            {
                throw new InvalidOperationException("Schranku se nepodarilo naplnit textem.");
            }

            memory = IntPtr.Zero;
        }
        finally
        {
            if (memory != IntPtr.Zero)
            {
                GlobalFree(memory);
            }

            CloseClipboard();
        }
    }

    public string GetWindowsClipboardText()
    {
        if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
        {
            return string.Empty;
        }

        if (!TryOpenClipboard())
        {
            throw new InvalidOperationException("Schranku se nepodarilo otevrit pro cteni.");
        }

        try
        {
            var data = GetClipboardData(ClipboardUnicodeTextFormat);
            if (data == IntPtr.Zero)
            {
                return string.Empty;
            }

            var pointer = GlobalLock(data);
            if (pointer == IntPtr.Zero)
            {
                return string.Empty;
            }

            try
            {
                return Marshal.PtrToStringUni(pointer) ?? string.Empty;
            }
            finally
            {
                GlobalUnlock(data);
            }
        }
        finally
        {
            CloseClipboard();
        }
    }

    public string GetFocusedAutomationId()
    {
        if (_windowAutomationId is null && TryGetActiveElement(out var activeElement))
        {
            return activeElement.GetAttribute("AutomationId") ?? string.Empty;
        }

        return GetFocusedAutomationIdFromAutomationTree();
    }

    public void WaitForMainWindowForeground()
    {
        if (_usesNovaWindows)
            return;

        // UIA can expose the logical selection while a different process receives keys.
        // Observe the foreground window, never activate it or resend a missed key.
        var main = WaitForElementByAccessibilityId("MainWindow");
        var expected = uint.Parse(main.GetAttribute("ProcessId")!, System.Globalization.CultureInfo.InvariantCulture);
        WaitUntilCondition(() =>
        {
            var handle = GetForegroundWindow();
            return handle != IntPtr.Zero && GetWindowThreadProcessId(handle, out var actual) != 0 && actual == expected;
        }, "The Vehimap process did not receive foreground activation before keyboard navigation.");
    }

    public string WaitForFocusedAutomationId(int timeoutSeconds = 12, params string[] automationIds)
    {
        var expected = automationIds
            .Where(id => !string.IsNullOrWhiteSpace(id))
            .ToHashSet(StringComparer.Ordinal);

        if (expected.Count == 0)
        {
            throw new ArgumentException("Je potřeba zadat alespoň jedno automation id.", nameof(automationIds));
        }

        var timeoutAt = DateTime.UtcNow.AddSeconds(timeoutSeconds);
        while (DateTime.UtcNow < timeoutAt)
        {
            var current = GetFocusedAutomationId();
            if (expected.Contains(current))
            {
                return current;
            }

            current = GetFocusedExpectedAutomationId(expected);
            if (expected.Contains(current))
            {
                return current;
            }

            Thread.Sleep(150);
        }

        CaptureDiagnostics($"Focus not found: {string.Join(", ", expected)}");
        throw new TimeoutException("Fokus se nepřesunul na očekávaný UI prvek.");
    }

    public void SendKeysToActiveElement(string text)
    {
        // WinAppDriver supports session keys, but not W3C key input sources.
        // Sending to the session also avoids refocusing an editor on every key.
        // NULL releases modifiers after each chord, including Shift+Tab and Ctrl+C.
        if (!_usesNovaWindows)
        {
            _driver.ExecuteCustomDriverCommand(WindowsKeysCommand, new Dictionary<string, object>
            {
                ["value"] = new[] { text + Keys.Null }
            });
            return;
        }

        if (TryGetActiveElement(out var activeElement))
        {
            activeElement.SendKeys(text);
            return;
        }

        new Actions(_driver).SendKeys(text).Perform();
    }

    public void WaitForElementToDisappearByAccessibilityId(string automationId, int timeoutSeconds = 12)
    {
        WaitUntilMissing(
            () => _driver.FindElements(AccessibilityLocator(automationId)).Any(element => element.Displayed),
            timeoutSeconds);
    }

    public void WaitUntilCondition(Func<bool> predicate, string failureMessage, int timeoutSeconds = 12)
    {
        var timeoutAt = DateTime.UtcNow.AddSeconds(timeoutSeconds);

        while (DateTime.UtcNow < timeoutAt)
        {
            if (predicate())
            {
                return;
            }

            Thread.Sleep(250);
        }

        CaptureDiagnostics(failureMessage);
        throw new TimeoutException(failureMessage);
    }

    private void CaptureDiagnostics(string reason)
    {
        var evidencePath = Environment.GetEnvironmentVariable("VEHIMAP_UI_EVIDENCE_PATH");
        if (!_isolatedLaunchOnly || string.IsNullOrWhiteSpace(evidencePath))
        {
            return;
        }

        try
        {
            Directory.CreateDirectory(evidencePath);
            var path = Path.Combine(evidencePath, $"ui-{Guid.NewGuid():N}.xml");
            File.WriteAllText(path, _driver.PageSource);
            Console.Error.WriteLine($"{reason}. UI tree: {path}. Window: {_driver.CurrentWindowHandle}; windows: {string.Join(", ", _driver.WindowHandles)}");
        }
        catch (Exception ex) when (ex is WebDriverException or IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine($"Could not capture UI diagnostics: {ex.Message}");
        }
    }

    public void Dispose()
    {
        if (_isolatedLaunchOnly)
        {
            ExitIsolatedApplication();
        }

        try
        {
            _driver.Quit();
        }
        catch
        {
        }

        if (!string.IsNullOrWhiteSpace(_temporaryAppRoot))
        {
            // A broken Appium connection is not proof of process exit. Preserve the
            // complete test copy if shutdown failed instead of deleting a running app.
            if (!WaitForApplicationExit(HasRunningApplication, () => Thread.Sleep(100)))
            {
                Console.Error.WriteLine($"Retaining isolated app because shutdown is unconfirmed: {_temporaryAppRoot}");
                return;
            }
            try
            {
                Directory.Delete(_temporaryAppRoot, true);
            }
            catch
            {
            }
        }
    }

    private bool HasRunningApplication()
    {
        var processes = System.Diagnostics.Process.GetProcessesByName(_appProcessName);
        try { return processes.Length > 0; }
        finally { foreach (var process in processes) process.Dispose(); }
    }

    internal static bool WaitForApplicationExit(Func<bool> isRunning, Action wait)
    {
        try
        {
            for (var attempt = 0; attempt < 50; attempt++)
            {
                if (!isRunning()) return true;
                wait();
            }
            return !isRunning();
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            return false;
        }
    }

    private void ExitIsolatedApplication()
    {
        _windowAutomationId = null;
        // Window Close is intentionally Minimize to Tray in Vehimap. Dismiss
        // test-owned dialogs, then use the actual application shutdown command.
        for (var attempt = 0; attempt < 8; attempt++)
        {
            try
            {
                // UIA may report the owner menu as enabled below a modal. Dismiss
                // the modal first rather than clicking through its blocked owner.
                var fileMenu = HasOpenModalWindow(_driver.PageSource)
                    ? null
                    : _driver.FindElements(MobileBy.AccessibilityId("FileMenuRoot"))
                        .FirstOrDefault(element => element.Displayed && element.Enabled);
                if (fileMenu is not null)
                {
                    if (!_driver.FindElements(MobileBy.AccessibilityId("FileExitAppButton")).Any(element => element.Displayed))
                    {
                        fileMenu.Click();
                    }
                    ClickByAccessibilityId("FileExitAppButton", 3);
                    return;
                }
            }
            catch (Exception ex) when (ex is WebDriverException or InvalidOperationException or TimeoutException or System.Xml.XmlException)
            {
                Console.Error.WriteLine($"Isolated UI teardown attempt {attempt + 1}: {ex.GetType().Name}: {ex.Message}");
            }

            try
            {
                SendKeysToActiveElement(Keys.Escape);
            }
            catch (WebDriverException ex)
            {
                Console.Error.WriteLine($"Could not dismiss a test dialog: {ex.Message}");
                return;
            }

            Thread.Sleep(200);
        }
    }

    internal static bool HasOpenModalWindow(string source) =>
        XDocument.Parse(source).Descendants().Any(element =>
            element.Name.LocalName == "Window"
            && string.Equals((string?)element.Attribute("IsModal"), "true", StringComparison.OrdinalIgnoreCase)
            && !string.Equals((string?)element.Attribute("IsOffscreen"), "true", StringComparison.OrdinalIgnoreCase));

    private static (string AppPath, string RootPath) CreateIsolatedLaunchCopy(string sourceAppPath, bool damagedDatabase)
    {
        var sourceRoot = Path.GetDirectoryName(sourceAppPath)
            ?? throw new InvalidOperationException("Nelze určit zdrojovou složku publish buildu.");
        var targetRoot = Path.Combine(Path.GetTempPath(), "vehimap-appium", Guid.NewGuid().ToString("N"));

        CopyDirectory(sourceRoot, targetRoot);
        SeedPortableData(Path.Combine(targetRoot, "data"), damagedDatabase);
        SeedLocalUpdateManifests(Path.Combine(targetRoot, "update"));

        return (Path.Combine(targetRoot, Path.GetFileName(sourceAppPath)), targetRoot);
    }

    private static WindowsDriver CreateDriver(
        DesktopUiTestConfiguration configuration,
        (string AppPath, string RootPath) isolatedLaunch)
    {
        Exception? launchError = null;
        try
        {
            return CreateDriverByLaunchingApp(configuration, isolatedLaunch);
        }
        catch (Exception ex) when (ex is WebDriverException or InvalidOperationException)
        {
            // Driver comparisons must not attach to an unrelated, already running user instance.
            if (!configuration.AllowRootWindowFallback)
            {
                throw;
            }

            launchError = ex;
        }

        if (TryFindMainWindowHandleViaRootSession(configuration, out var windowHandle, out var rootError))
        {
            return CreateDriverFromWindowHandle(configuration, windowHandle);
        }

        throw new InvalidOperationException(
            "WinAppDriver spustil nebo hledal aplikaci, ale nepodařilo se dohledat hlavní okno přes přímé spuštění ani přes Root UI Automation session.",
            rootError ?? launchError);
    }

    private static WindowsDriver CreateDriverByLaunchingApp(
        DesktopUiTestConfiguration configuration,
        (string AppPath, string RootPath) isolatedLaunch)
    {
        var options = CreateBaseWindowsOptions(configuration);
        options.App = isolatedLaunch.AppPath;
        options.AddAdditionalAppiumOption("appWorkingDir", isolatedLaunch.RootPath);
        if (!configuration.UsesNovaWindows)
        {
            options.AddAdditionalAppiumOption("ms:waitForAppLaunch", configuration.AppLaunchWaitSeconds);
            if (configuration.ForceQuitIsolatedApplication)
            {
                // Closing Vehimap's main window minimizes it to the tray. Let the
                // driver terminate only the isolated app it launched on session end.
                options.AddAdditionalAppiumOption("ms:forcequit", true);
            }
        }

        return new WindowsDriver(configuration.ServerUri, options, configuration.CommandTimeout);
    }

    private static WindowsDriver CreateDriverFromWindowHandle(DesktopUiTestConfiguration configuration, string windowHandle)
    {
        var options = CreateBaseWindowsOptions(configuration);
        options.AddAdditionalAppiumOption("appTopLevelWindow", windowHandle);

        return new WindowsDriver(configuration.ServerUri, options, configuration.CommandTimeout);
    }

    private static AppiumOptions CreateBaseWindowsOptions(DesktopUiTestConfiguration configuration)
    {
        var options = new AppiumOptions();
        options.PlatformName = "Windows";
        options.AutomationName = configuration.AutomationName;
        if (!configuration.UsesNovaWindows)
        {
            options.DeviceName = "WindowsPC";
        }
        return options;
    }

    private static bool TryFindMainWindowHandleViaRootSession(
        DesktopUiTestConfiguration configuration,
        out string windowHandle,
        out Exception? error)
    {
        windowHandle = string.Empty;
        error = null;

        WindowsDriver? rootDriver = null;
        try
        {
            var rootOptions = CreateBaseWindowsOptions(configuration);
            rootOptions.App = "Root";

            rootDriver = new WindowsDriver(configuration.ServerUri, rootOptions, configuration.CommandTimeout);
            rootDriver.Manage().Timeouts().ImplicitWait = TimeSpan.FromMilliseconds(250);

            foreach (var element in FindVehimapWindowCandidates(rootDriver))
            {
                if (TryGetWindowHandle(element, out windowHandle))
                {
                    return true;
                }
            }
        }
        catch (Exception ex) when (ex is WebDriverException or InvalidOperationException)
        {
            error = ex;
        }
        finally
        {
            try
            {
                rootDriver?.Quit();
            }
            catch
            {
            }
        }

        return false;
    }

    private static IEnumerable<IWebElement> FindVehimapWindowCandidates(WindowsDriver rootDriver)
    {
        foreach (var title in new[] { "Vehimap Nightly", "Vehimap Beta", "Vehimap" })
        {
            foreach (var element in SafeFindElementsByName(rootDriver, title))
            {
                yield return element;
            }
        }

        foreach (var element in SafeFindElements(rootDriver, "//*[contains(@Name,'Vehimap')]"))
        {
            yield return element;
        }

        foreach (var element in SafeFindElements(rootDriver, "//*[@NativeWindowHandle>'0' and contains(@Name,'Vehimap')]"))
        {
            yield return element;
        }
    }

    private static IReadOnlyCollection<IWebElement> SafeFindElementsByName(WindowsDriver rootDriver, string name)
    {
        try
        {
            return rootDriver.FindElements("name", name);
        }
        catch (WebDriverException)
        {
            return Array.Empty<IWebElement>();
        }
    }

    private static IReadOnlyCollection<IWebElement> SafeFindElements(WindowsDriver rootDriver, string xpath)
    {
        try
        {
            return rootDriver.FindElements(By.XPath(xpath));
        }
        catch (WebDriverException)
        {
            return Array.Empty<IWebElement>();
        }
    }

    private static bool TryGetWindowHandle(IWebElement element, out string windowHandle)
    {
        windowHandle = string.Empty;

        var name = element.GetAttribute(NameAttribute) ?? string.Empty;
        if (!name.Contains("Vehimap", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var nativeWindowHandle = element.GetAttribute(NativeWindowHandleAttribute) ?? string.Empty;
        return TryConvertNativeWindowHandle(nativeWindowHandle, out windowHandle);
    }

    private static bool TryConvertNativeWindowHandle(string nativeWindowHandle, out string windowHandle)
    {
        windowHandle = string.Empty;
        if (string.IsNullOrWhiteSpace(nativeWindowHandle))
        {
            return false;
        }

        if (long.TryParse(nativeWindowHandle, out var decimalHandle) && decimalHandle > 0)
        {
            windowHandle = decimalHandle.ToString("x");
            return true;
        }

        var trimmed = nativeWindowHandle.StartsWith("0x", StringComparison.OrdinalIgnoreCase)
            ? nativeWindowHandle[2..]
            : nativeWindowHandle;

        if (long.TryParse(trimmed, System.Globalization.NumberStyles.HexNumber, null, out var hexHandle) && hexHandle > 0)
        {
            windowHandle = trimmed;
            return true;
        }

        return false;
    }

    private static void CopyDirectory(string sourceRoot, string targetRoot)
    {
        Directory.CreateDirectory(targetRoot);

        foreach (var directory in Directory.GetDirectories(sourceRoot, "*", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(sourceRoot, directory);
            Directory.CreateDirectory(Path.Combine(targetRoot, relative));
        }

        foreach (var file in Directory.GetFiles(sourceRoot, "*", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(sourceRoot, file);
            var destination = Path.Combine(targetRoot, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            File.Copy(file, destination, true);
        }
    }

    private static void SeedPortableData(string dataPath, bool damagedDatabase)
    {
        if (Directory.Exists(dataPath))
        {
            Directory.Delete(dataPath, true);
        }

        Directory.CreateDirectory(dataPath);
        Directory.CreateDirectory(Path.Combine(dataPath, "attachments", "veh_1"));
        File.WriteAllText(
            Path.Combine(dataPath, "attachments", "veh_1", "appium-copy.txt"),
            "Record attachment for Appium resolved path clipboard smoke.");
        if (damagedDatabase)
        {
            File.WriteAllText(Path.Combine(dataPath, "vehimap.db"), "damaged database");
            return;
        }

        var now = DateTime.Now;
        var currentYear = now.Year;
        var futureDate = now.AddMonths(2);
        var pastDate = now.AddMonths(-2);
        var historyDate = now.AddDays(-30);
        var firstFuelDate = now.AddDays(-45);
        var partialFuelDate = now.AddDays(-30);
        var fuelDate = now.AddDays(-15);

        File.WriteAllText(Path.Combine(dataPath, "vehicles.tsv"), """
# Vehimap data v4
veh_1	Milena	Osobní vozidla	Rodinné auto	Škoda 120L	1AB2345	1988	43		08/2099	05/2025	06/2099
veh_2	Božena	Osobní vozidla	Srazové	Škoda 100	2AB3456	1976	38		09/2099	07/2025	10/2099
""");

        File.WriteAllText(Path.Combine(dataPath, "vehicle_meta.tsv"), """
# Vehimap meta v2
veh_1	Běžný provoz		benzín			
veh_2	Veterán		benzín			
""");

        File.WriteAllText(Path.Combine(dataPath, "history.tsv"), $$"""
# Vehimap history v1
hist_1	veh_1	{{historyDate:dd.MM.yyyy}}	Servis	123000	2500	Výměna oleje
""");
        File.WriteAllText(Path.Combine(dataPath, "fuel.tsv"), $$"""
# Vehimap fuel v2
fuel_0	veh_1	{{firstFuelDate:dd.MM.yyyy}}	122900	35	1600	1	Natural 95	FuelSave	Shell Brno	Doplňovací plná nádrž pro analýzu
fuel_partial	veh_1	{{partialFuelDate:dd.MM.yyyy}}	123100	18	900	0	Natural 95	FuelSave	Shell Brno	Mezilehlé tankování pro analýzu
fuel_1	veh_1	{{fuelDate:dd.MM.yyyy}}	123450	38.5	1890	1	Natural 95	FuelSave	Shell Brno	Dálnice
""");
        File.WriteAllText(Path.Combine(dataPath, "records.tsv"), $$"""
# Vehimap records v2
rec_1	veh_1	Povinné ručení	Kooperativa {{currentYear}}	Kooperativa	01/{{currentYear}}	{{futureDate:MM/yyyy}}	2000	external		Platná smlouva
rec_2	veh_1	Doklad	Propadlá pojistka	Test	01/{{pastDate.Year}}	{{pastDate:MM/yyyy}}	500	external		Původní smlouva
rec_3	veh_1	Doklad	Appium copy attachment	Test	01/{{currentYear}}		100	managed	attachments/veh_1/appium-copy.txt	File for resolved path clipboard smoke
""");
        File.WriteAllText(Path.Combine(dataPath, "reminders.tsv"), $$"""
# Vehimap reminders v2
rem_1	veh_1	Objednat servis	{{futureDate:dd.MM.yyyy}}	14	Neopakovat	Běžná servisní kontrola
rem_2	veh_1	Propadlá připomínka	{{pastDate:dd.MM.yyyy}}	7	Neopakovat	Kontrola starého termínu
""");
        File.WriteAllText(Path.Combine(dataPath, "maintenance.tsv"), $$"""
# Vehimap maintenance v1
mnt_1	veh_1	Motorový olej	15000	12	{{historyDate:dd.MM.yyyy}}	123000	1	Každoroční servis
""");
        File.WriteAllText(Path.Combine(dataPath, "settings.ini"), """
[app]
language=cs-CZ
technical_reminder_days=30
green_card_reminder_days=30
maintenance_reminder_days=21
maintenance_reminder_km=1000
show_dashboard_on_launch=0
""");
    }

    private static void SeedLocalUpdateManifests(string updatePath)
    {
        Directory.CreateDirectory(updatePath);
        foreach (var (manifestName, channel) in new[]
        {
            ("latest-dotnet-win-x64.ini", "stable"),
            ("latest-dotnet-beta-win-x64.ini", "beta"),
            ("latest-dotnet-nightly-win-x64.ini", "nightly")
        })
        {
            File.WriteAllText(Path.Combine(updatePath, manifestName), $$"""
[release]
version=0.0.0
published_at=2026-01-01
notes_url=https://github.com/vlcekapps/Vehimap/releases
channel={{channel}}
""");
        }
    }

    private static IWebElement WaitUntil(Func<IWebElement> factory, int timeoutSeconds)
    {
        var timeoutAt = DateTime.UtcNow.AddSeconds(timeoutSeconds);
        Exception? lastError = null;

        while (DateTime.UtcNow < timeoutAt)
        {
            try
            {
                var element = factory();
                if (element.Displayed)
                {
                    return element;
                }
            }
            catch (Exception ex) when (ex is WebDriverException or InvalidOperationException)
            {
                lastError = ex;
            }

            Thread.Sleep(250);
        }

        throw new TimeoutException("Požadovaný UI prvek se v Appium session neobjevil.", lastError);
    }

    private bool TryGetActiveElement(out IWebElement element)
    {
        try
        {
            element = _driver.SwitchTo().ActiveElement();
            return true;
        }
        catch (WebDriverException)
        {
            element = null!;
            return false;
        }
        catch (InvalidOperationException)
        {
            element = null!;
            return false;
        }
    }

    private string GetFocusedAutomationIdFromAutomationTree()
    {
        foreach (var element in FindFocusedElements())
        {
            var automationId = element.GetAttribute("AutomationId") ?? string.Empty;
            if (!string.IsNullOrWhiteSpace(automationId))
            {
                return automationId;
            }
        }

        return string.Empty;
    }

    private string GetFocusedExpectedAutomationId(IReadOnlySet<string> expectedAutomationIds)
    {
        foreach (var automationId in expectedAutomationIds)
        {
            try
            {
                foreach (var element in _driver.FindElements(AccessibilityLocator(automationId)))
                {
                    if (IsElementFocused(element))
                    {
                        return automationId;
                    }
                }
            }
            catch (WebDriverException)
            {
            }
        }

        return string.Empty;
    }

    private IReadOnlyCollection<IWebElement> FindFocusedElements()
    {
        try
        {
            return _driver.FindElements(By.XPath($"{WindowScope}//*[@HasKeyboardFocus='True' or @HasKeyboardFocus='true' or @HasKeyboardFocus='1']"));
        }
        catch (WebDriverException)
        {
            return Array.Empty<IWebElement>();
        }
    }

    private static bool IsElementFocused(IWebElement element)
    {
        foreach (var attributeName in new[] { "HasKeyboardFocus", "Focused", "focused" })
        {
            string value;
            try
            {
                value = element.GetAttribute(attributeName) ?? string.Empty;
            }
            catch (WebDriverException)
            {
                continue;
            }

            if (value.Equals("true", StringComparison.OrdinalIgnoreCase) || value.Equals("1", StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    private static bool TryOpenClipboard()
    {
        for (var attempt = 0; attempt < 10; attempt++)
        {
            if (OpenClipboard(IntPtr.Zero))
            {
                return true;
            }

            Thread.Sleep(50);
        }

        return false;
    }

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool OpenClipboard(IntPtr owner);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool CloseClipboard();

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool EmptyClipboard();

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr GetClipboardData(uint format);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr SetClipboardData(uint format, IntPtr memory);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr GlobalAlloc(uint flags, UIntPtr bytes);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr GlobalLock(IntPtr memory);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GlobalUnlock(IntPtr memory);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr GlobalFree(IntPtr memory);

    private static void WaitUntilMissing(Func<bool> predicate, int timeoutSeconds)
    {
        var timeoutAt = DateTime.UtcNow.AddSeconds(timeoutSeconds);

        while (DateTime.UtcNow < timeoutAt)
        {
            try
            {
                if (!predicate())
                {
                    return;
                }
            }
            catch (Exception ex) when (ex is WebDriverException or InvalidOperationException)
            {
                return;
            }

            Thread.Sleep(250);
        }

        throw new TimeoutException("Požadovaný UI prvek nezmizel ve stanoveném čase.");
    }
}
