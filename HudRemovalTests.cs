partial class Shell
{
    void TestHudRemoval()
    {
        void Check(bool value, string message) { if (!value) throw new Exception("HUD removal: " + message); }
        var old = SnapshotNow(); var browser = tiles[5];
        string key = HudKey(browser, layoutId), pinKey = PosKey(browser.Page) + ":pin", saved = Get(key), savedPin = Get(pinKey);
        bool priorPause = hudBrowserNavigationPaused; hudBrowserNavigationPaused = true;
        try
        {
            OpenHud(browser.Page); browser.Spec = browser.Spec with { Url = "https://example.com/keep", Locked = true }; SyncHud();
            Check(browser.Host.ContextMenu?.Items.OfType<MenuItem>().Any(item => Equals(item.Header, "Remove from HUD")) == true, "context menu missing");
            HudTestClick(hudBar, "Remove");
            Check(!browser.Page.Pinned && browser.Host.Visibility == Visibility.Collapsed && browser.Spec.Url == "https://example.com/keep", "toolbar did not remove locked widget or erased URL");
            UndoHud(false); Check(browser.Page.Pinned && selected == browser && browser.Spec.Url.EndsWith("/keep"), "undo did not restore widget and selection");
            UndoHud(true); Check(!browser.Page.Pinned, "redo did not remove widget");
            FinishHud(true); LoadLayout(); Check(!browser.Page.Pinned && browser.Spec.Url.EndsWith("/keep"), "saved removal lost state");
            browser.Page.Pinned = true; OpenHud(browser.Page); HudProperties(browser); HudTestUrl().Text = "javascript:alert(1)";
            HudTestClick(popup, "Remove from HUD"); Check(!browser.Page.Pinned && propertiesTarget == null, "properties remove was blocked by invalid draft");
            UndoHud(false); Check(browser.Page.Pinned && selected == browser && browser.Spec.Url.EndsWith("/keep"), "properties removal undo lost saved page");
            var edit = browser.Host.ContextMenu!.Items.OfType<MenuItem>().First(item => Equals(item.Header, "Edit…"));
            edit.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent)); Check(propertiesTarget == browser && HudTestUrl() != null, "context Edit did not open settings");
            bool Delete(IInputElement focus, ModifierKeys modifiers = ModifierKeys.None)
            {
                var keyEvent = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(this)!, 0, Key.Delete) { RoutedEvent = Keyboard.PreviewKeyDownEvent };
                DispatchKeys(keyEvent, modifiers, focus);
                return keyEvent.Handled;
            }
            Check(!Delete(HudTestUrl()) && browser.Page.Pinned, "Delete inside properties removed widget");
            HudTestClick(popup, "Cancel"); Pick(browser);
            Check(!Delete(new TextBox()) && browser.Page.Pinned, "Delete in text field removed widget");
            Check(!Delete(browser.Host, ModifierKeys.Shift) && browser.Page.Pinned, "Shift+Delete removed widget");
            Check(Delete(browser.Host) && !browser.Page.Pinned, "Delete shortcut did not remove selected widget");
            FinishHud(false); Check(browser.Page.Pinned && browser.Spec.Url.EndsWith("/keep"), "HUD Cancel did not restore removal");
            OpenHud(browser.Page);
            var remove = browser.Host.ContextMenu!.Items.OfType<MenuItem>().First(item => Equals(item.Header, "Remove from HUD"));
            remove.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent)); Check(!browser.Page.Pinned, "context Remove did not remove widget");
            FinishHud(false);
        }
        finally
        {
            if (designing) FinishHud(false); ClosePopup(); Put(key, saved); Put(pinKey, savedPin); RestoreSnapshot(old); hudBrowserNavigationPaused = priorPause;
        }
    }
}
