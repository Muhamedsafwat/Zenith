using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace Zenith.Core.Common;

/// <summary>
/// Minimal observable base shared by core configuration models and UI wrappers.
/// Configuration objects are edited by the UI while the raw-input thread reads them;
/// primitive property writes are atomic and callers validate ranges before use.
/// </summary>
public abstract class ObservableObject : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    protected bool SetProperty<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
        {
            return false;
        }

        field = value;
        OnPropertyChanged(propertyName);
        return true;
    }

    protected void OnPropertyChanged([CallerMemberName] string? propertyName = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}
