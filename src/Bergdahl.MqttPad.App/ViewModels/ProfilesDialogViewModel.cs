using System.Collections.ObjectModel;
using Bergdahl.MqttPad.Core.Connection;
using Bergdahl.MqttPad.Core.Profiles;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Bergdahl.MqttPad.App.ViewModels;

/// <summary>What the profiles dialog returns when saved.</summary>
public sealed record ProfilesDialogResult(IReadOnlyList<ServerProfile> Profiles, Guid? SelectedProfileId);

/// <summary>The profiles dialog: a list of profiles and a form for the selected one. Nothing is saved until Save.</summary>
public partial class ProfilesDialogViewModel : ViewModelBase
{
    public ProfilesDialogViewModel(IEnumerable<ServerProfile> profiles, Guid? selectedProfileId, bool addNew)
    {
        Profiles = new ObservableCollection<ProfileEditorViewModel>(profiles.Select(p => new ProfileEditorViewModel(p)));
        SelectedProfile = Profiles.FirstOrDefault(p => p.Id == selectedProfileId) ?? Profiles.FirstOrDefault();
        if (addNew || Profiles.Count == 0)
        {
            Add();
        }
    }

    public ObservableCollection<ProfileEditorViewModel> Profiles { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelection))]
    [NotifyCanExecuteChangedFor(nameof(DuplicateCommand), nameof(DeleteCommand), nameof(TestConnectionCommand))]
    public partial ProfileEditorViewModel? SelectedProfile { get; set; }

    public bool HasSelection => SelectedProfile is not null;

    [ObservableProperty]
    public partial string? TestResult { get; set; }

    [ObservableProperty]
    public partial bool TestSucceeded { get; set; }

    /// <summary>Set when saving was refused, to say why.</summary>
    [ObservableProperty]
    public partial string? SaveError { get; set; }

    /// <summary>Raised with the result when the dialog should close; null means cancelled.</summary>
    public event Action<ProfilesDialogResult?>? CloseRequested;

    partial void OnSelectedProfileChanged(ProfileEditorViewModel? value)
    {
        TestResult = null;
    }

    [RelayCommand]
    private void Add()
    {
        var profile = new ProfileEditorViewModel(new ServerProfile());
        Profiles.Add(profile);
        SelectedProfile = profile;
    }

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private void Duplicate()
    {
        var source = SelectedProfile!.ToProfile();
        source.Id = Guid.NewGuid();
        source.Name = $"{source.Name} (copy)";
        source.ClientId = ServerProfile.NewClientId();
        var copy = new ProfileEditorViewModel(source);
        Profiles.Insert(Profiles.IndexOf(SelectedProfile) + 1, copy);
        SelectedProfile = copy;
    }

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private void Delete()
    {
        var index = Profiles.IndexOf(SelectedProfile!);
        Profiles.RemoveAt(index);
        SelectedProfile = Profiles.Count == 0 ? null : Profiles[Math.Min(index, Profiles.Count - 1)];
    }

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private async Task TestConnectionAsync(CancellationToken cancellationToken)
    {
        var editor = SelectedProfile!;
        if (!editor.Validate())
        {
            TestSucceeded = false;
            TestResult = "Fix the marked fields first.";
            return;
        }

        TestResult = null;
        var error = await MqttSession.TestAsync(editor.ToProfile(), cancellationToken: cancellationToken);
        if (SelectedProfile != editor)
        {
            return;
        }

        TestSucceeded = error is null;
        TestResult = error ?? "Connected and subscribed.";
    }

    [RelayCommand]
    private void Save()
    {
        var invalid = Profiles.Where(p => !p.Validate()).ToList();
        if (invalid.Count > 0)
        {
            SelectedProfile = invalid[0];
            SaveError = invalid.Count == 1
                ? $"Fix the marked fields in {invalid[0].Title} first."
                : $"Fix the marked fields in {invalid.Count} profiles first.";
            return;
        }

        SaveError = null;
        CloseRequested?.Invoke(new ProfilesDialogResult(Profiles.Select(p => p.ToProfile()).ToList(), SelectedProfile?.Id));
    }

    [RelayCommand]
    private void Cancel() => CloseRequested?.Invoke(null);
}
