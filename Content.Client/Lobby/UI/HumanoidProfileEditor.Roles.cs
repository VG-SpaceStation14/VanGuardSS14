using System.Linq;
using System.Numerics;
using Content.Client._VanGuard.Styling;
using Content.Client.Stylesheets;
using Content.Client.Lobby.UI.Loadouts;
using Content.Client.Lobby.UI.Roles;
using Content.Shared.Clothing;
using Content.Shared.Preferences;
using Content.Shared.Preferences.Loadouts;
using Content.Shared.Roles;
using Robust.Client.Graphics;
using Robust.Shared.Utility;
using Robust.Client.UserInterface;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Prototypes;

namespace Content.Client.Lobby.UI;

public sealed partial class HumanoidProfileEditor
{

    /// <summary>
    /// Temporary override of their selected job, used to preview roles.
    /// </summary>
    public JobPrototype? JobOverride;

    // One at a time.
    private LoadoutWindow? _loadoutWindow;

    private List<(string, RequirementsSelector)> _jobPriorities = new();

    private readonly Dictionary<string, BoxContainer> _jobCategories;

    // VG-Tweak Start: antagonist pictures are kept from the VanGuard build.
    private const string AntagIconPath = "/Textures/_VanGuard/Interface/Antagonists/antag_icons.rsi";
    // VG-Tweak End

    /// <summary>
    /// Updates selected job priorities to the profile's.
    /// </summary>
    private void UpdateJobPriorities()
    {
        foreach (var (jobId, prioritySelector) in _jobPriorities)
        {
            var priority = Profile?.JobPriorities.GetValueOrDefault(jobId, JobPriority.Never) ?? JobPriority.Never;
            prioritySelector.Select((int)priority);
        }
    }

    /// <summary>
    /// Refresh all loadouts.
    /// </summary>
    public void RefreshLoadouts()
    {
        _loadoutWindow?.Dispose();
    }

    private void OpenLoadout(JobPrototype? jobProto, RoleLoadout roleLoadout, RoleLoadoutPrototype roleLoadoutProto)
    {
        _loadoutWindow?.Dispose();
        _loadoutWindow = null;
        var collection = IoCManager.Instance;

        if (collection == null || _playerManager.LocalSession == null || Profile == null)
            return;

        JobOverride = jobProto;
        var session = _playerManager.LocalSession;

        _loadoutWindow = new LoadoutWindow(Profile, roleLoadout, roleLoadoutProto, _playerManager.LocalSession, collection)
        {
            Title = Loc.GetString("loadout-window-title-loadout", ("job", $"{jobProto?.LocalizedName}")),
        };

        // Refresh the buttons etc.
        _loadoutWindow.RefreshLoadouts(roleLoadout, session, collection);
        _loadoutWindow.OpenCenteredLeft();

        _loadoutWindow.OnNameChanged += name =>
        {
            roleLoadout.EntityName = name;
            Profile = Profile.WithLoadout(roleLoadout);
            SetDirty();
        };

        _loadoutWindow.OnLoadoutPressed += (loadoutGroup, loadoutProto) =>
        {
            roleLoadout.AddLoadout(loadoutGroup, loadoutProto, _prototypeManager);
            _loadoutWindow.RefreshLoadouts(roleLoadout, session, collection);
            Profile = Profile?.WithLoadout(roleLoadout);
            ReloadPreview();
        };

        _loadoutWindow.OnLoadoutUnpressed += (loadoutGroup, loadoutProto) =>
        {
            roleLoadout.RemoveLoadout(loadoutGroup, loadoutProto, _prototypeManager);
            _loadoutWindow.RefreshLoadouts(roleLoadout, session, collection);
            Profile = Profile?.WithLoadout(roleLoadout);
            ReloadPreview();
        };

        JobOverride = jobProto;
        ReloadPreview();

        _loadoutWindow.OnClose += () =>
        {
            JobOverride = null;
            ReloadPreview();
        };

        if (Profile is null)
            return;

        UpdateJobPriorities();
    }

    /// <summary>
    /// Refreshes all job selectors.
    /// </summary>
    public void RefreshJobs()
    {
        JobList.RemoveAllChildren();
        _jobCategories.Clear();
        _jobPriorities.Clear();
        var firstCategory = true;

        // Get all displayed departments
        var departments = new List<DepartmentPrototype>();
        foreach (var department in _prototypeManager.EnumeratePrototypes<DepartmentPrototype>())
        {
            if (department.EditorHidden)
                continue;

            departments.Add(department);
        }

        departments.Sort(DepartmentUIComparer.Instance);

        var resourceCache = IoCManager.Resolve<IResourceCache>();
        var gearTexturePath = "/Textures/Interface/VerbIcons/settings.svg.192dpi.png";

        var items = new[]
        {
                ("humanoid-profile-editor-job-priority-never-button", (int) JobPriority.Never),
                ("humanoid-profile-editor-job-priority-low-button", (int) JobPriority.Low),
                ("humanoid-profile-editor-job-priority-medium-button", (int) JobPriority.Medium),
                ("humanoid-profile-editor-job-priority-high-button", (int) JobPriority.High),
            };

        foreach (var department in departments)
        {
            var departmentName = Loc.GetString(department.Name);

            if (!_jobCategories.TryGetValue(department.ID, out var category))
            {
                category = new BoxContainer
                {
                    Orientation = LayoutOrientation.Vertical,
                    Name = department.ID,
                    ToolTip = Loc.GetString("humanoid-profile-editor-jobs-amount-in-department-tooltip",
                        ("departmentName", departmentName))
                };

                if (firstCategory)
                {
                    firstCategory = false;
                }
                else
                {
                    // VG-Tweak Start: the separator between department sections must
                    // stay outside the colored department panel. Inside it showed up as
                    // dead space above the department name, pushing the contents of
                    // every block except the first one down.
                    JobList.AddChild(new Control
                    {
                        MinSize = new Vector2(0, 23),
                    });
                    // VG-Tweak End
                }

                // VG-Tweak Start: department colours stay prototype-driven, but the
                // surfaces use the shared VG panel geometry.
                category.AddChild(new PanelContainer
                {
                    PanelOverride = VgStyleBoxes.DepartmentHeader(department.Color),
                    Children =
                        {
                            new Label
                            {
                                Text = Loc.GetString("humanoid-profile-editor-department-jobs-label",
                                    ("departmentName", departmentName)),
                            }
                        }
                });

                var departmentPanel = new PanelContainer
                {
                    HorizontalExpand = true,
                    Margin = new Thickness(0, 0, 0, 10),
                    PanelOverride = VgStyleBoxes.DepartmentBody(department.Color),
                };
                departmentPanel.AddChild(category);

                _jobCategories[department.ID] = category;
                JobList.AddChild(departmentPanel);
                // VG-Tweak End
            }

            var jobs = department.Roles.Select(jobId => _prototypeManager.Index(jobId))
                .Where(job => job.SetPreference)
                .ToArray();

            if (JobUIComparer.TryCreate(_prototypeManager, null, out var comparer))
                Array.Sort(jobs, comparer);

            foreach (var job in jobs)
            {
                // VG-Tweak Start: compact row panel with the same RequirementsSelector as upstream.
                var jobContainer = new BoxContainer()
                {
                    Orientation = LayoutOrientation.Horizontal,
                    SeparationOverride = 4,
                };

                var selector = new RequirementsSelector()
                {
                    Margin = new Thickness(3f, 3f, 3f, 0f),
                };
                selector.OnOpenGuidebook += OnOpenGuidebook;

                var icon = new TextureRect
                {
                    TextureScale = new Vector2(2, 2),
                    VerticalAlignment = VAlignment.Center
                };
                var jobIcon = _prototypeManager.Index(job.Icon);
                icon.Texture = _sprite.Frame0(jobIcon.Icon);
                selector.Setup(items, job.LocalizedName, 200, job.LocalizedDescription, icon, job.Guides);

                if (!_requirements.IsAllowed(job, (HumanoidCharacterProfile?)_preferencesManager.Preferences?.SelectedCharacter, out var reason))
                {
                    selector.LockRequirements(reason);
                }
                else
                {
                    selector.UnlockRequirements();
                }

                selector.OnSelected += selectedPrio =>
                {
                    var selectedJobPrio = (JobPriority)selectedPrio;
                    Profile = Profile?.WithJobPriority(job.ID, selectedJobPrio);

                    foreach (var (jobId, other) in _jobPriorities)
                    {
                        // Sync other selectors with the same job in case of multiple department jobs
                        if (jobId == job.ID)
                        {
                            other.Select(selectedPrio);
                            continue;
                        }

                        if (selectedJobPrio != JobPriority.High || (JobPriority)other.Selected != JobPriority.High)
                            continue;

                        // Lower any other high priorities to medium.
                        other.Select((int)JobPriority.Medium);
                        Profile = Profile?.WithJobPriority(jobId, JobPriority.Medium);
                    }

                    // TODO: Only reload on high change (either to or from).
                    ReloadPreview();

                    UpdateJobPriorities();
                    SetDirty();
                };

                // VG-Tweak Start: gear icon instead of the upstream text button.
                var loadoutWindowBtn = new TextureButton()
                {
                    SetSize = new Vector2(24, 24),
                    HorizontalAlignment = HAlignment.Right,
                    VerticalAlignment = VAlignment.Center,
                    Margin = new Thickness(3f, 3f, 0f, 0f),
                    ToolTip = Loc.GetString("lobby-character-preview-panel-character-setup-button"),
                };

                if (resourceCache.TryGetResource<TextureResource>(gearTexturePath, out var gearTexture))
                    loadoutWindowBtn.TextureNormal = gearTexture;
                // VG-Tweak End

                // If no loadout found then disabled button
                if (!_prototypeManager.TryIndex<RoleLoadoutPrototype>(LoadoutSystem.GetJobPrototype(job.ID), out var roleLoadoutProto))
                {
                    loadoutWindowBtn.Disabled = true;
                }
                // else
                else
                {
                    loadoutWindowBtn.OnPressed += args =>
                    {
                        RoleLoadout? loadout = null;

                        // Clone so we don't modify the underlying loadout.
                        Profile?.Loadouts.TryGetValue(LoadoutSystem.GetJobPrototype(job.ID), out loadout);
                        loadout = loadout?.Clone();

                        if (loadout == null)
                        {
                            loadout = new RoleLoadout(roleLoadoutProto.ID);
                            loadout.SetDefault(Profile, _playerManager.LocalSession, _prototypeManager);
                        }

                        OpenLoadout(job, loadout, roleLoadoutProto);
                    };
                }

                _jobPriorities.Add((job.ID, selector));
                jobContainer.AddChild(selector);
                jobContainer.AddChild(loadoutWindowBtn);

                jobContainer.Margin = new Thickness(4, 2);
                category.AddChild(new PanelContainer
                {
                    HorizontalExpand = true,
                    Margin = new Thickness(0, 0, 0, 2),
                    StyleClasses = { VgStyleClass.PanelInset },
                    Children = { jobContainer }
                });
                // VG-Tweak End
            }
        }

        UpdateJobPriorities();
    }

    // VG-Tweak Start: upstream antag preference logic with the VanGuard antagonist pictures.
    public void RefreshAntags()
    {
        AntagGrid.RemoveAllChildren();

        var antags = _prototypeManager.EnumeratePrototypes<AntagPrototype>()
            .Where(a => a.SetPreference)
            .OrderBy(a => Loc.GetString(a.Name))
            .ToList();

        if (antags.Count == 0)
        {
            AntagGrid.AddChild(new Label
            {
                Text = Loc.GetString("humanoid-profile-editor-no-antags"),
                StyleClasses = { StyleClass.LabelWeak },
                HorizontalAlignment = HAlignment.Center
            });
            return;
        }

        var cache = IoCManager.Resolve<IResourceCache>();
        cache.TryGetResource<RSIResource>(new ResPath(AntagIconPath), out var rsiResource);
        var rsi = rsiResource?.RSI;

        Texture? GetIcon(string antagId, bool available, bool enabled)
        {
            if (rsi == null)
                return null;

            var suffix = !available ? "disable" : enabled ? "on" : "off";
            if (rsi.TryGetState($"{antagId}-{suffix}", out var state)
                || rsi.TryGetState($"{antagId}-off", out state))
            {
                return state.Frame0;
            }

            return null;
        }

        foreach (var antag in antags)
        {
            var isAvailable = _requirements.IsAllowed(antag,
                (HumanoidCharacterProfile?)_preferencesManager.Preferences?.SelectedCharacter, out var reason);
            var isEnabled = Profile?.AntagPreferences.Contains(antag.ID) == true;

            // Upstream behaviour: unavailable antagonists are removed from the profile.
            if (!isAvailable && isEnabled)
            {
                Profile = Profile?.WithAntagPreference(antag.ID, false);
                SetDirty();
                isEnabled = false;
            }

            var card = new ContainerButton
            {
                MinWidth = 148,
                MaxWidth = 148,
                Disabled = !isAvailable,
                ToolTip = !isAvailable
                    ? reason?.ToString() ?? Loc.GetString("role-timer-locked")
                    : Loc.GetString(antag.Objective),
            };

            var content = new BoxContainer
            {
                Orientation = LayoutOrientation.Vertical,
                SeparationOverride = 4,
                HorizontalExpand = true,
                Margin = new Thickness(8, 8, 8, 8),
            };

            var iconControl = new Control
            {
                SetSize = new Vector2(104, 104),
                HorizontalAlignment = HAlignment.Center,
                MouseFilter = Control.MouseFilterMode.Ignore,
            };

            var iconTexture = new TextureRect
            {
                HorizontalAlignment = HAlignment.Stretch,
                VerticalAlignment = VAlignment.Stretch,
                Stretch = TextureRect.StretchMode.KeepAspectCentered,
                MouseFilter = Control.MouseFilterMode.Ignore,
            };
            iconControl.AddChild(iconTexture);

            if (antag.Guides is { Count: > 0 })
            {
                var guideButton = new TextureButton
                {
                    SetSize = new Vector2(26, 26),
                    HorizontalAlignment = HAlignment.Left,
                    VerticalAlignment = VAlignment.Top,
                    TextureNormal = cache.GetResource<TextureResource>("/Textures/Interface/VerbIcons/information.svg.192dpi.png"),
                    ToolTip = Loc.GetString("humanoid-profile-editor-guidebook-button-tooltip"),
                };

                guideButton.OnPressed += _ =>
                {
                    var guides = antag.Guides.ToList();
                    OnOpenGuidebook?.Invoke(guides);
                };

                iconControl.AddChild(guideButton);
            }

            var check = new Label
            {
                Text = "✓",
                StyleClasses = { StyleClass.Highlight },
                HorizontalAlignment = HAlignment.Right,
                VerticalAlignment = VAlignment.Top,
                Margin = new Thickness(0, 2, 4, 0),
                MouseFilter = Control.MouseFilterMode.Ignore,
            };
            iconControl.AddChild(check);

            content.AddChild(iconControl);

            var nameLabel = new Label
            {
                Text = Loc.GetString(antag.Name),
                HorizontalAlignment = HAlignment.Center,
                HorizontalExpand = true,
                MaxWidth = 132,
                ToolTip = Loc.GetString(antag.Name),
                MouseFilter = Control.MouseFilterMode.Ignore,
            };
            if (!isAvailable)
                nameLabel.AddStyleClass(StyleClass.LabelWeak);
            content.AddChild(nameLabel);

            var statusLabel = new Label
            {
                StyleClasses = { StyleClass.LabelSubText },
                HorizontalAlignment = HAlignment.Center,
                HorizontalExpand = true,
                MaxWidth = 132,
                MouseFilter = Control.MouseFilterMode.Ignore,
            };
            content.AddChild(statusLabel);

            card.AddChild(content);
            AntagGrid.AddChild(card);

            void UpdateCard()
            {
                var enabledNow = Profile?.AntagPreferences.Contains(antag.ID) == true;

                card.SetOnlyStyleClass(!isAvailable
                    ? VgStyleClass.PanelDisabled
                    : enabledNow
                        ? VgStyleClass.PanelAccent
                        : VgStyleClass.Panel);

                if (GetIcon(antag.ID, isAvailable, enabledNow) is { } icon)
                    iconTexture.Texture = icon;

                check.Visible = isAvailable && enabledNow;
                statusLabel.Text = !isAvailable
                    ? Loc.GetString("humanoid-profile-editor-antag-status-unavailable")
                    : enabledNow
                        ? Loc.GetString("humanoid-profile-editor-antag-status-selected")
                        : string.Empty;
                statusLabel.Visible = statusLabel.Text.Length > 0;
            }

            card.OnPressed += _ =>
            {
                if (!isAvailable)
                    return;

                var newState = !(Profile?.AntagPreferences.Contains(antag.ID) == true);
                Profile = Profile?.WithAntagPreference(antag.ID, newState);
                SetDirty();
                UpdateCard();
            };

            UpdateCard();
        }
    }
    // VG-Tweak End
}
