namespace NamePlaceThing.UI
{
    public interface ISettingsFormHandler
    {
        /// <summary>The player changed a setting in this form.</summary>
        void OnSettingsFormChanged(SettingsForm form);
    }
}
