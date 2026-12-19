using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;

namespace CustomerDesk;

public enum CustomerTier
{
    Bronze,
    Silver,
    Gold,
    Platinum,
}

/// <summary>A bindable business object: INotifyPropertyChanged and IDataErrorInfo, as data-bound forms use them.</summary>
public sealed class Customer : INotifyPropertyChanged, IDataErrorInfo
{
    private string _name = "";
    private string _city = "";
    private string _country = "";
    private DateTime _since = DateTime.Today;
    private decimal _credit;
    private bool _active = true;
    private CustomerTier _tier;

    public int Id { get; set; }

    public string Name { get => _name; set => Set(ref _name, value); }

    public string City { get => _city; set => Set(ref _city, value); }

    public string Country { get => _country; set => Set(ref _country, value); }

    public DateTime Since { get => _since; set => Set(ref _since, value); }

    public decimal Credit { get => _credit; set => Set(ref _credit, value); }

    public bool Active { get => _active; set => Set(ref _active, value); }

    public CustomerTier Tier { get => _tier; set => Set(ref _tier, value); }

    public event PropertyChangedEventHandler? PropertyChanged;

    [Browsable(false)]
    public string Error => "";

    [Browsable(false)]
    public string this[string columnName] => columnName switch
    {
        nameof(Name) when string.IsNullOrWhiteSpace(Name) => "The name is required.",
        nameof(Credit) when Credit < 0 => "The credit cannot be negative.",
        _ => "",
    };

    private void Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (!EqualityComparer<T>.Default.Equals(field, value))
        {
            field = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        }
    }

    public static BindingList<Customer> Load(string path)
    {
        var list = new BindingList<Customer>();
        foreach (string line in File.ReadLines(path).Skip(1))
        {
            string[] f = line.Split(',');
            if (f.Length < 8)
            {
                continue;
            }

            list.Add(new Customer
            {
                Id = int.Parse(f[0], CultureInfo.InvariantCulture),
                Name = f[1],
                City = f[2],
                Country = f[3],
                Since = DateTime.Parse(f[4], CultureInfo.InvariantCulture),
                Credit = decimal.Parse(f[5], CultureInfo.InvariantCulture),
                Active = bool.Parse(f[6]),
                Tier = Enum.Parse<CustomerTier>(f[7]),
            });
        }

        return list;
    }
}
