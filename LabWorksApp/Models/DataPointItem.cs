using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;

namespace LabWorksApp.Models;

public class DataPointItem : INotifyPropertyChanged
{
    private int _index;
    private double _x;
    private double _y;
    private double? _linearPredicted;
    private double? _quadraticPredicted;

    public int Index
    {
        get => _index;
        set
        {
            if (_index != value)
            {
                _index = value;
                OnPropertyChanged();
            }
        }
    }

    public double X
    {
        get => _x;
        set
        {
            if (!_x.Equals(value))
            {
                _x = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(FormattedX));
            }
        }
    }

    public double Y
    {
        get => _y;
        set
        {
            if (!_y.Equals(value))
            {
                _y = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(FormattedY));
                OnPropertyChanged(nameof(LinearResidual));
                OnPropertyChanged(nameof(QuadraticResidual));
                OnPropertyChanged(nameof(FormattedLinearErr));
                OnPropertyChanged(nameof(FormattedQuadErr));
            }
        }
    }

    public double? LinearPredicted
    {
        get => _linearPredicted;
        set
        {
            _linearPredicted = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(FormattedLinearY));
            OnPropertyChanged(nameof(LinearResidual));
            OnPropertyChanged(nameof(FormattedLinearErr));
        }
    }

    public double? QuadraticPredicted
    {
        get => _quadraticPredicted;
        set
        {
            _quadraticPredicted = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(FormattedQuadY));
            OnPropertyChanged(nameof(QuadraticResidual));
            OnPropertyChanged(nameof(FormattedQuadErr));
        }
    }

    public double? LinearResidual => LinearPredicted.HasValue ? Y - LinearPredicted.Value : null;
    public double? QuadraticResidual => QuadraticPredicted.HasValue ? Y - QuadraticPredicted.Value : null;

    public string FormattedX => X.ToString("G6", CultureInfo.InvariantCulture);
    public string FormattedY => Y.ToString("G6", CultureInfo.InvariantCulture);
    public string FormattedLinearY => LinearPredicted.HasValue ? LinearPredicted.Value.ToString("F4") : "—";
    public string FormattedLinearErr => LinearResidual.HasValue ? LinearResidual.Value.ToString("F4") : "—";
    public string FormattedQuadY => QuadraticPredicted.HasValue ? QuadraticPredicted.Value.ToString("F4") : "—";
    public string FormattedQuadErr => QuadraticResidual.HasValue ? QuadraticResidual.Value.ToString("F4") : "—";

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}
