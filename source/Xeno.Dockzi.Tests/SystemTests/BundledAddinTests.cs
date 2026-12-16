namespace Xeno.Dockzi.Tests.SystemTests;

using System;
using System.Threading;
using System.Windows.Forms;
using Lite.EventIpc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Xeno.Dockzi.Config;
using Xeno.Dockzi.ExtensionModel.SystemTray;
using Xeno.Dockzi.Managers;
using Xeno.Dockzi.PomodoroAddin.Domain;
using Xeno.Dockzi.PomodoroAddin.Managers;
using Xeno.Dockzi.Services;
using Xeno.Dockzi.Services.Addins;
using Xeno.Dockzi.SidebarAddin.Managers;
using Xeno.Dockzi.SidebarAddin.Services;
using Xeno.Dockzi.Tests.Helpers;
using Xeno.Dockzi.VeraCryptAddin;
using Xeno.Dockzi.VeraCryptAddin.Services;

[TestClass]
[DoNotParallelize]
public class BundledAddinTests
{
  [TestMethod]
  public void BundledModuleDiscoveryRegistersAllInstalledBundles()
  {
    var services = new ServiceCollection().AddDockzi();
    services.AddBundledAddinServices(System.IO.Path.GetDirectoryName(typeof(PomodoroManager).Assembly.Location));
    services.AddSingleton(new SettingsManager(StorageMethod.UnitTest));

    using var provider = services.BuildServiceProvider(new ServiceProviderOptions
    {
      ValidateOnBuild = true,
      ValidateScopes = true,
    });

    Assert.IsNotNull(provider.GetRequiredService<PomodoroManager>());
    Assert.IsNotNull(provider.GetRequiredService<SidebarManager>());
    Assert.IsNotNull(provider.GetRequiredService<VeraCryptManager>());
  }

  [TestCleanup]
  public void Cleanup() => TestHelpers.CleanTestsFolder();

  [TestInitialize]
  public void Initialize() => TestHelpers.PrepareTestsFolder();

  [TestMethod]
  public void ModulesRegisterSharedManagersAndSafeLazyServices()
  {
    using var fixture = new Fixture();
    using var first = fixture.Provider.CreateScope();
    using var second = fixture.Provider.CreateScope();

    Assert.AreSame(first.ServiceProvider.GetRequiredService<PomodoroManager>(), second.ServiceProvider.GetRequiredService<PomodoroManager>());
    Assert.AreSame(first.ServiceProvider.GetRequiredService<SidebarManager>(), second.ServiceProvider.GetRequiredService<SidebarManager>());
    Assert.AreSame(first.ServiceProvider.GetRequiredService<VeraCryptManager>(), second.ServiceProvider.GetRequiredService<VeraCryptManager>());
    Assert.AreEqual(0, fixture.Timer.StartCount);
    Assert.AreEqual(0, fixture.Windows.Created);
    Assert.AreEqual(0, fixture.Volumes.MountCount);
    Assert.AreEqual(0, fixture.Volumes.DismountCount);
  }

  [TestMethod]
  public void PomodoroEditorsShareRunningManagerAndPersistWithoutRestartingTimer()
  {
    RunSta(() =>
    {
      using var fixture = new Fixture();
      var manager = fixture.Provider.GetRequiredService<PomodoroManager>();
      manager.OnStart(string.Empty);
      Xeno.Dockzi.PomodoroAddin.Views.PreferencePage firstPage;
      using (var scope = fixture.Provider.CreateScope())
      {
        var handler = (Xeno.Dockzi.PomodoroAddin.Handlers.PreferenceHandler)scope.ServiceProvider.GetRequiredService<AddinFactory>().Create(typeof(Xeno.Dockzi.PomodoroAddin.Handlers.PreferenceHandler));
        handler.InitializePage();
        firstPage = (Xeno.Dockzi.PomodoroAddin.Views.PreferencePage)handler.Page;
        Find<TextBox>(firstPage, "TxtDuration").Text = "7";

        Assert.IsTrue(firstPage.IsModified);
        Assert.IsTrue(firstPage.OnSave());
        Assert.AreEqual(7, manager.SettingTimerDuration);
        Assert.AreEqual(25, manager.RemainingMinutes);
      }

      Assert.IsTrue(firstPage.IsDisposed);

      using var nextScope = fixture.Provider.CreateScope();
      var secondPage = nextScope.ServiceProvider.GetRequiredService<Xeno.Dockzi.PomodoroAddin.Views.PreferencePage>();

      Assert.AreEqual("7", Find<TextBox>(secondPage, "TxtDuration").Text);
      Assert.IsFalse(secondPage.IsModified);
      Assert.IsTrue(fixture.Timer.IsRunning);
      Assert.AreEqual(1, fixture.Timer.StartCount);

      fixture.Settings.SaveFile();
      var reloaded = new SettingsManager(StorageMethod.UnitTest);
      reloaded.LoadFile();

      Assert.AreEqual("7", reloaded.GetValue(Xeno.Dockzi.PomodoroAddin.Constants.AddinId, Xeno.Dockzi.PomodoroAddin.Constants.KeyDuration));
    });
  }

  [TestMethod]
  public void PomodoroTicksPauseResumeAndDisposalUseOneTimer()
  {
    using var fixture = new Fixture();
    fixture.Settings.SetValue(Xeno.Dockzi.PomodoroAddin.Constants.AddinId, Xeno.Dockzi.PomodoroAddin.Constants.KeyDuration, "2");

    var manager = fixture.Provider.GetRequiredService<PomodoroManager>();
    int iconEvents = 0;

    Action<SystemTrayChangeIconRequest> icon = _ => iconEvents++;
    fixture.Provider.GetRequiredService<IEventAggregator>().Subscribe(icon);
    manager.OnStart(string.Empty);

    Assert.AreEqual(2, manager.RemainingMinutes);

    fixture.Timer.RaiseTick();
    Assert.AreEqual(1, manager.RemainingMinutes);

    manager.OnPause(string.Empty);
    Assert.IsFalse(fixture.Timer.IsRunning);

    fixture.Timer.RaiseTick();
    Assert.AreEqual(1, manager.RemainingMinutes);

    manager.OnPause(string.Empty);
    Assert.IsTrue(fixture.Timer.IsRunning);
    fixture.Timer.RaiseTick();

    Assert.AreEqual(Xeno.Dockzi.PomodoroAddin.TimerState.Done, manager.CurrentState);
    Assert.IsFalse(fixture.Timer.IsRunning);
    Assert.IsGreaterThanOrEqualTo(3, iconEvents);

    fixture.Provider.Dispose();

    int eventsBeforeDisposedTick = iconEvents;
    fixture.Timer.RaiseTick();

    Assert.AreEqual(eventsBeforeDisposedTick, iconEvents);
    Assert.AreEqual(0, fixture.Timer.SubscriberCount);
    Assert.IsTrue(fixture.Timer.IsDisposed);
    Assert.ThrowsExactly<ObjectDisposedException>(() => manager.OnStart(string.Empty));

    GC.KeepAlive(icon);
  }

  [TestMethod]
  public void SidebarEditorLoadsIndependentFieldsAndCancelKeepsSettings()
  {
    RunSta(() =>
    {
      using var fixture = new Fixture();
      const string id = "Sidebar";

      fixture.Settings.SetValue(id, "BackgroundImage", "wallpaper.png");
      fixture.Settings.SetValue(id, "ScreenArea", "2");
      fixture.Settings.SetValue(id, "ScreenOrientation", "1");
      fixture.Settings.SetValue(id, "ScreenNumber", "1");
      fixture.Settings.SetValue(id, "Opacity", "70");

      using (var scope = fixture.Provider.CreateScope())
      {
        var page = scope.ServiceProvider.GetRequiredService<Xeno.Dockzi.SidebarAddin.Views.PreferencesPage>();
        Assert.AreEqual(2, Find<ComboBox>(page, "ComboScreenArea").SelectedIndex);
        Assert.AreEqual(0, Find<ComboBox>(page, "ComboScreenOrientaiton").SelectedIndex);

        Find<ComboBox>(page, "ComboScreenArea").SelectedIndex = 3;
        Find<ComboBox>(page, "ComboScreenOrientaiton").SelectedIndex = 0;

        Assert.IsTrue(page.OnSave());
      }

      Assert.AreEqual("3", fixture.Settings.GetValue(id, "ScreenArea"));
      Assert.AreEqual("1", fixture.Settings.GetValue(id, "ScreenOrientation"));
      Assert.AreEqual("1", fixture.Settings.GetValue(id, "ScreenNumber"));
      Assert.AreEqual("wallpaper.png", fixture.Settings.GetValue(id, "BackgroundImage"));

      using (var scope = fixture.Provider.CreateScope())
      {
        var page = scope.ServiceProvider.GetRequiredService<Xeno.Dockzi.SidebarAddin.Views.PreferencesPage>();
        Find<ComboBox>(page, "ComboScreenArea").SelectedIndex = 4;
      }

      Assert.AreEqual("3", fixture.Settings.GetValue(id, "ScreenArea"));
      Assert.AreEqual(0, fixture.Windows.Created);
    });
  }

  [TestMethod]
  public void SidebarEnableShowsImmediatelyEvenWhenStartupDisplayIsOff()
  {
    using var fixture = new Fixture();
    fixture.Settings.SetValue("Sidebar", "ShowSidebars", "False");
    var manager = fixture.Provider.GetRequiredService<SidebarManager>();
    using var utility = new Xeno.Dockzi.SidebarAddin.Handlers.UtilityHandler(manager);
    utility.Execute();

    Assert.AreEqual(0, fixture.Windows.Created);

    utility.OnEnabled();
    utility.OnEnabled();
    Assert.AreEqual(1, fixture.Windows.Created);

    manager.ApplySettings();
    Assert.AreEqual(1, fixture.Windows.Created);

    var window = fixture.Windows.Last;
    utility.Shutdown();
    Assert.AreEqual(1, window.CloseCount);

    utility.OnEnabled();
    Assert.AreEqual(2, fixture.Windows.Created);
  }

  [TestMethod]
  public void SidebarSettingsPreviewImmediatelyAndCancelRestoresSavedAppearance()
  {
    RunSta(() =>
    {
      using var fixture = new Fixture();
      fixture.Settings.SetValue("Sidebar", "ScreenArea", "1");
      fixture.Settings.SetValue("Sidebar", "Opacity", "90");

      var manager = fixture.Provider.GetRequiredService<SidebarManager>();
      manager.ShowSidebars();
      var window = fixture.Windows.Last;

      using (var scope = fixture.Provider.CreateScope())
      {
        var page = scope.ServiceProvider.GetRequiredService<Xeno.Dockzi.SidebarAddin.Views.PreferencesPage>();
        Find<ComboBox>(page, "ComboScreenArea").SelectedIndex = 3;
        Find<TrackBar>(page, "Opacity").Value = 60;
        Find<CheckBox>(page, "ChkAutoHide").Checked = false;

        Assert.AreEqual(Xeno.Dockzi.SidebarAddin.Domain.ScreenArea.Top, window.Appearance.ScreenArea);
        Assert.AreEqual(60, window.Appearance.Opacity);
        Assert.IsFalse(window.Appearance.AutoHide);
        Assert.AreEqual("1", fixture.Settings.GetValue("Sidebar", "ScreenArea"));
      }

      Assert.AreEqual(Xeno.Dockzi.SidebarAddin.Domain.ScreenArea.Left, window.Appearance.ScreenArea);
      Assert.AreEqual(90, window.Appearance.Opacity);
      Assert.IsTrue(window.Appearance.AutoHide);
      Assert.AreEqual(1, fixture.Windows.Created);
      using (var scope = fixture.Provider.CreateScope())
      {
        var page = scope.ServiceProvider.GetRequiredService<Xeno.Dockzi.SidebarAddin.Views.PreferencesPage>();
        Find<ComboBox>(page, "ComboScreenArea").SelectedIndex = 2;
        Find<CheckBox>(page, "ChkAutoHide").Checked = false;

        Assert.IsTrue(page.OnSave());
        Find<ComboBox>(page, "ComboScreenArea").SelectedIndex = 4;
      }

      Assert.AreEqual(Xeno.Dockzi.SidebarAddin.Domain.ScreenArea.Right, window.Appearance.ScreenArea);
      Assert.IsFalse(window.Appearance.AutoHide);
      Assert.AreEqual("2", fixture.Settings.GetValue("Sidebar", "ScreenArea"));
    });
  }

  [TestMethod]
  public void SidebarWindowHasSingleOwnerAndClosesAtShutdown()
  {
    using var fixture = new Fixture();
    var manager = fixture.Provider.GetRequiredService<SidebarManager>();
    manager.ShowSidebars();
    manager.ShowSidebars();

    Assert.AreEqual(1, fixture.Windows.Created);

    fixture.Windows.Last.Close();
    manager.ShowSidebars();

    Assert.AreEqual(2, fixture.Windows.Created);

    var last = fixture.Windows.Last;
    fixture.Provider.Dispose();
    Assert.AreEqual(1, last.CloseCount);
    Assert.AreEqual(0, last.SubscriberCount);
    Assert.ThrowsExactly<ObjectDisposedException>(() => manager.ShowSidebars());
  }

  [TestMethod]
  public void VeraCryptEditorPersistsProtectedValuesWithoutPerformingVolumeOperations()
  {
    RunSta(() =>
    {
      using var fixture = new Fixture();
      using (var scope = fixture.Provider.CreateScope())
      {
        var page = scope.ServiceProvider.GetRequiredService<Xeno.Dockzi.VeraCryptAddin.Views.PreferencesPage>();
        var openExplorer = Find<CheckBox>(page, "ChkOpenExplorerAfterMount");

        Assert.IsFalse(openExplorer.Checked);
        Assert.IsFalse(page.IsModified);

        openExplorer.Checked = true;
        Assert.IsTrue(page.IsModified);
        Assert.IsFalse(fixture.Provider.GetRequiredService<VeraCryptManager>().SettingOpenExplorerAfterMount);

        Find<TextBox>(page, "TxtHcPath").Text = "sample.hc";
        Find<TextBox>(page, "TxtHcPass").Text = "test-value";
        Find<CheckBox>(page, "ChkOnStartMount").Checked = true;
        Find<CheckBox>(page, "ChkOnExitDismount").Checked = true;
        Assert.IsTrue(page.OnSave());
      }

      Assert.AreEqual("protected:sample.hc", fixture.Settings.GetValue("VeraCryptAddin", "HcPath"));
      Assert.AreEqual("protected:test-value", fixture.Settings.GetValue("VeraCryptAddin", "HcPass"));

      fixture.Settings.SaveFile();
      var reloaded = new SettingsManager(StorageMethod.UnitTest);
      reloaded.LoadFile();
      Assert.AreEqual("protected:sample.hc", reloaded.GetValue("VeraCryptAddin", "HcPath"));

      Assert.IsTrue(new ApplicationSettings(reloaded).GetBool("VeraCryptAddin", "OpenExplorerAfterMount", false));

      using (var reopenedScope = fixture.Provider.CreateScope())
      {
        var reopened = reopenedScope.ServiceProvider.GetRequiredService<Xeno.Dockzi.VeraCryptAddin.Views.PreferencesPage>();
        Assert.IsTrue(Find<CheckBox>(reopened, "ChkOpenExplorerAfterMount").Checked);
        Find<CheckBox>(reopened, "ChkOpenExplorerAfterMount").Checked = false;
      }

      Assert.IsTrue(fixture.Provider.GetRequiredService<VeraCryptManager>().SettingOpenExplorerAfterMount);
      fixture.Provider.Dispose();
      Assert.AreEqual(0, fixture.Volumes.MountCount);
      Assert.AreEqual(0, fixture.Volumes.DismountCount);
    });
  }

  [TestMethod]
  public void VeraCryptUsesSubstituteOperationsAndPreservesExitCodes()
  {
    using var fixture = new Fixture();
    var settings = fixture.Provider.GetRequiredService<ISettingsService>();
    settings.SetValue("VeraCryptAddin", "InstallPath", "fake-veracrypt.exe");
    settings.SetValue("VeraCryptAddin", "HcDrive", "Z");
    settings.SetValue("VeraCryptAddin", "HcPath", "protected:volume.hc");
    settings.SetValue("VeraCryptAddin", "HcPass", "protected:test-value");
    settings.SetValue("VeraCryptAddin", "ForceDismounts", true);

    var manager = fixture.Provider.GetRequiredService<VeraCryptManager>();

    Assert.AreEqual(17, manager.OnMount(string.Empty));
    Assert.AreEqual("volume.hc", fixture.Volumes.Path);
    Assert.AreEqual("test-value", fixture.Volumes.Password);
    fixture.Volumes.Mounted = true;
    Assert.AreEqual(23, manager.OnDismount(string.Empty));
    Assert.IsTrue(fixture.Volumes.Force);
    Assert.AreEqual(1, fixture.Volumes.MountCount);
    Assert.AreEqual(1, fixture.Volumes.DismountCount);
  }

  [TestMethod]
  public void SidebarShortcutEditorSavesSelectionAndTracksDockChanges()
  {
    RunSta(() =>
    {
      using var fixture = new Fixture();
      var model = fixture.Provider.GetRequiredService<Xeno.Dockzi.SidebarAddin.ViewModels.ToolbarViewModel>();
      Assert.IsTrue(model.AddPaths(new[] { "https://example.com/first", "https://example.com/second" }, 0));
      using var scope = fixture.Provider.CreateScope();
      using var page = scope.ServiceProvider.GetRequiredService<Xeno.Dockzi.SidebarAddin.Views.PreferencesPage>();
      page.StartPosition = FormStartPosition.Manual;
      page.Location = new System.Drawing.Point(-32000, -32000);
      page.ShowInTaskbar = false;
      page.ClientSize = new System.Drawing.Size(460, 380);
      page.Show();
      var tabs = Find<TabControl>(page, "SidebarTabs");
      Assert.AreEqual("General", tabs.TabPages[0].Text);
      tabs.SelectedIndex = 1;
      Application.DoEvents();

      var list = Find<ListView>(page, "ShortcutList");
      Assert.AreEqual(2, list.Items.Count);
      Assert.AreEqual(new System.Drawing.Size(16, 16), list.SmallImageList.ImageSize);
      Assert.AreEqual(new System.Drawing.Size(32, 32), Find<PictureBox>(page, "ShortcutIcon").Size);
      Assert.AreEqual("Cmd", list.Columns[2].Text);
      int previousWidth = list.Width;
      page.Width += 120;
      Assert.IsGreaterThan(previousWidth, list.Width);
      string id = model.Items[1].Item.Id;
      list.Items[0].Selected = false;
      list.Items[1].Selected = true;
      Find<TextBox>(page, "ShortcutName").Text = "Project website";
      Find<TextBox>(page, "ShortcutCommand").Text = "https://example.org/project";
      Find<Button>(page, "SaveShortcut").PerformClick();
      Application.DoEvents();

      Assert.AreEqual(id, list.SelectedItems[0].Tag);
      Assert.AreEqual("Project website", model.Items[1].Title);
      var saved = fixture.Provider.GetRequiredService<ILauncherStore>().Load();
      Assert.AreEqual("https://example.org/project", saved[1].Target);
      Assert.IsTrue(model.AddPaths(new[] { "https://example.com/third" }, 2));
      Application.DoEvents();
      Assert.AreEqual(3, list.Items.Count);
      Assert.AreEqual(id, list.SelectedItems[0].Tag);
      page.Close();
    });
  }

  private static T Find<T>(Control parent, string name)
    where T : Control => (T)parent.Controls.Find(name, true)[0];

  private static void RunSta(Action action)
  {
    Exception failure = null;
    var thread = new Thread(() =>
    {
      try
      {
        action();
      }
      catch (Exception ex)
      {
        failure = ex;
      }
    });

    thread.SetApartmentState(ApartmentState.STA);
    thread.Start();
    thread.Join();

    if (failure != null)
      System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
  }

  private sealed class Fixture : IDisposable
  {
    public Fixture()
    {
      Settings.SetValue(Xeno.Dockzi.PomodoroAddin.Constants.AddinId, Xeno.Dockzi.PomodoroAddin.Constants.KeyAlertSound, "False");

      var services = new ServiceCollection().AddDockzi();
      services.AddSingleton(Settings);
      services.AddSingleton<IPomodoroTimer>(_ => Timer);
      services.AddSingleton<ISidebarWindowFactory>(Windows);
      services.AddSingleton<IVeraCryptOperations>(Volumes);
      services.AddSingleton<ISecretProtector>(new TestSecrets());

      new Xeno.Dockzi.PomodoroAddin.ServiceModule().ConfigureServices(services);
      new Xeno.Dockzi.SidebarAddin.ServiceModule().ConfigureServices(services);
      new Xeno.Dockzi.VeraCryptAddin.ServiceModule().ConfigureServices(services);

      Provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
    }

    public ServiceProvider Provider { get; }

    public SettingsManager Settings { get; } = new(StorageMethod.UnitTest);

    public TestTimer Timer { get; } = new();

    public TestVolumes Volumes { get; } = new();

    public TestWindows Windows { get; } = new();

    public void Dispose() => Provider.Dispose();
  }

  private sealed class TestSecrets : ISecretProtector
  {
    public string Decrypt(string value) => value.StartsWith("protected:", StringComparison.Ordinal) ? value.Substring(10) : value;

    public string Encrypt(string value) => "protected:" + value;
  }

  private sealed class TestTimer : IPomodoroTimer
  {
    public event EventHandler Tick;

    public bool IsDisposed { get; private set; }

    public bool IsRunning { get; private set; }

    public int StartCount { get; private set; }

    public int SubscriberCount => Tick?.GetInvocationList().Length ?? 0;

    public void Dispose()
    {
      IsDisposed = true;
      IsRunning = false;
    }

    public void RaiseTick() => Tick?.Invoke(this, EventArgs.Empty);

    public void Start()
    {
      IsRunning = true;
      StartCount++;
    }

    public void Stop() => IsRunning = false;
  }

  private sealed class TestVolumes : IVeraCryptOperations
  {
    public int DismountCount { get; private set; }

    public bool Force { get; private set; }

    public int MountCount { get; private set; }

    public bool Mounted { get; set; }

    public string Password { get; private set; }

    public string Path { get; private set; }

    public int Dismount(string executable, string drive, string path, bool force)
    {
      DismountCount++;
      Force = force;
      return 23;
    }

    public System.Collections.Generic.IReadOnlyList<string> GetMountedDrives() => Mounted ? new[] { @"Z:\" } : Array.Empty<string>();

    public bool IsDriveInUse(string drive) => Mounted;

    public bool IsInstalled(string executable) => true;

    public int Mount(string executable, string drive, string path, string password)
    {
      MountCount++;
      Path = path;
      Password = password;

      return 17;
    }

    public void OpenInExplorer(string drive) => throw new NotSupportedException();
  }

  private sealed class TestWindow : ISidebarWindow
  {
    public event EventHandler Closed;

    public Xeno.Dockzi.SidebarAddin.Domain.SidebarAppearance Appearance { get; private set; }

    public int CloseCount { get; private set; }

    public int SubscriberCount => Closed?.GetInvocationList().Length ?? 0;

    public void ApplySettings(Xeno.Dockzi.SidebarAddin.Domain.SidebarAppearance appearance) => Appearance = appearance;

    public void Close()
    {
      CloseCount++;
      Closed?.Invoke(this, EventArgs.Empty);
    }

    public void Show()
    {
    }
  }

  private sealed class TestWindows : ISidebarWindowFactory
  {
    public int Created { get; private set; }

    public TestWindow Last { get; private set; }

    public ISidebarWindow Create()
    {
      Created++;
      return Last = new TestWindow();
    }
  }
}
