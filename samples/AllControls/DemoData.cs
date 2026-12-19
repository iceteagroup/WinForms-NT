// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.ComponentModel;
using System.Data;

namespace AllControls;

/// <summary>A city with its country and location (the MapView markers and the address data).</summary>
public sealed record City(string Name, string Country, double Latitude, double Longitude, int Population);

/// <summary>A person of the generated company (TreeView, ListView, binding, OrgChart).</summary>
public sealed class Person : INotifyPropertyChanged, IEditableObject
{
    private Person? _backup;

    private string _firstName = string.Empty;
    private string _lastName = string.Empty;
    private string _email = string.Empty;
    private string _department = string.Empty;
    private decimal _salary;
    private DateTime _hireDate;
    private bool _active = true;
    private int _rating;

    public event PropertyChangedEventHandler? PropertyChanged;

    [Category("Identity")]
    public int Id { get; set; }

    [Category("Identity")]
    public string FirstName { get => _firstName; set => Set(ref _firstName, value, nameof(FirstName)); }

    [Category("Identity")]
    public string LastName { get => _lastName; set => Set(ref _lastName, value, nameof(LastName)); }

    [Category("Identity"), ReadOnly(true)]
    public string Name => FirstName + " " + LastName;

    [Category("Contact")]
    public string Email { get => _email; set => Set(ref _email, value, nameof(Email)); }

    [Category("Contact")]
    public string City { get; set; } = string.Empty;

    [Category("Contact")]
    public string Country { get; set; } = string.Empty;

    [Category("Job")]
    public string Department { get => _department; set => Set(ref _department, value, nameof(Department)); }

    [Category("Job")]
    public string Title { get; set; } = string.Empty;

    [Category("Job")]
    public int ManagerId { get; set; }

    [Category("Job")]
    public decimal Salary { get => _salary; set => Set(ref _salary, value, nameof(Salary)); }

    [Category("Job")]
    public DateTime HireDate { get => _hireDate; set => Set(ref _hireDate, value, nameof(HireDate)); }

    [Category("Job")]
    public bool Active { get => _active; set => Set(ref _active, value, nameof(Active)); }

    [Category("Job"), Description("0 to 5 stars")]
    public int Rating { get => _rating; set => Set(ref _rating, Math.Clamp(value, 0, 5), nameof(Rating)); }

    public override string ToString() => Name;

    /// <summary>IEditableObject: BindingSource.CancelEdit restores the values of BeginEdit (undo of the edits of the current item).</summary>
    public void BeginEdit() => _backup ??= (Person)MemberwiseClone();

    public void EndEdit() => _backup = null;

    public void CancelEdit()
    {
        if (_backup is { } b)
        {
            _backup = null;
            FirstName = b.FirstName;
            LastName = b.LastName;
            Email = b.Email;
            Department = b.Department;
            Salary = b.Salary;
            HireDate = b.HireDate;
            Active = b.Active;
            Rating = b.Rating;
        }
    }

    private void Set<T>(ref T field, T value, string name)
    {
        if (!EqualityComparer<T>.Default.Equals(field, value))
        {
            field = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
            if (name is nameof(FirstName) or nameof(LastName))
            {
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Name)));
            }
        }
    }
}

/// <summary>Seeded generators of realistic data: the same seed gives the same data on every run and platform.</summary>
public static class DemoData
{
    public static readonly string[] FirstNames =
    [
        "Ada", "Alan", "Grace", "Linus", "Margaret", "Dennis", "Barbara", "Ken", "Frances", "Edsger", "Katherine", "Donald",
        "Hedy", "Tim", "Radia", "Guido", "Anita", "Bjarne", "Sophie", "James", "Adele", "John", "Shafi", "Niklaus",
        "Lena", "Omar", "Nadia", "Kenji", "Francesca", "Mateo", "Aisha", "Lucas", "Mei", "Noah", "Elena", "Ravi",
        "Ingrid", "Pablo", "Yuki", "Chloé", "Tomás", "Zara", "Henrik", "Amara", "Luca", "Priya", "Jonas", "Leila",
        "Marco", "Saoirse", "Diego", "Hana", "Felix", "Anouk", "Kofi", "Isla", "Arjun", "Maja", "Emre", "Olga",
    ];

    public static readonly string[] LastNames =
    [
        "Lovelace", "Turing", "Hopper", "Torvalds", "Hamilton", "Ritchie", "Liskov", "Thompson", "Allen", "Dijkstra",
        "Johnson", "Knuth", "Lamarr", "Berners-Lee", "Perlman", "van Rossum", "Borg", "Stroustrup", "Wilson", "Gosling",
        "Goldberg", "Backus", "Goldwasser", "Wirth", "Berg", "Haddad", "Duarte", "Watanabe", "Longo", "García", "Khan",
        "Martin", "Chen", "Patel", "Rossi", "Sharma", "Larsen", "Romero", "Tanaka", "Dubois", "Silva", "Ahmed", "Nilsson",
        "Okafor", "Bianchi", "Iyer", "Weber", "Nasser", "Conti", "Kovač", "Fernández", "Kim", "Schulz", "de Vries",
        "Mensah", "Murphy", "Reddy", "Nowak", "Yilmaz", "Ivanova",
    ];

    public static readonly City[] Cities =
    [
        new("New York", "United States", 40.71, -74.01, 8_336_000), new("Los Angeles", "United States", 34.05, -118.24, 3_822_000),
        new("Chicago", "United States", 41.88, -87.63, 2_665_000), new("Seattle", "United States", 47.61, -122.33, 749_000),
        new("Toronto", "Canada", 43.65, -79.38, 2_794_000), new("Vancouver", "Canada", 49.28, -123.12, 662_000),
        new("Mexico City", "Mexico", 19.43, -99.13, 9_209_000), new("São Paulo", "Brazil", -23.55, -46.63, 11_451_000),
        new("Buenos Aires", "Argentina", -34.60, -58.38, 3_121_000), new("Lima", "Peru", -12.05, -77.04, 9_943_000),
        new("Bogotá", "Colombia", 4.71, -74.07, 7_901_000), new("Santiago", "Chile", -33.45, -70.67, 6_257_000),
        new("London", "United Kingdom", 51.51, -0.13, 8_982_000), new("Manchester", "United Kingdom", 53.48, -2.24, 553_000),
        new("Dublin", "Ireland", 53.35, -6.26, 592_000), new("Paris", "France", 48.86, 2.35, 2_102_000),
        new("Marseille", "France", 43.30, 5.37, 873_000), new("Berlin", "Germany", 52.52, 13.40, 3_755_000),
        new("Hamburg", "Germany", 53.55, 9.99, 1_892_000), new("Munich", "Germany", 48.14, 11.58, 1_512_000),
        new("Frankfurt", "Germany", 50.11, 8.68, 773_000), new("Madrid", "Spain", 40.42, -3.70, 3_332_000),
        new("Barcelona", "Spain", 41.39, 2.17, 1_636_000), new("Lisbon", "Portugal", 38.72, -9.14, 545_000),
        new("Rome", "Italy", 41.90, 12.50, 2_761_000), new("Milan", "Italy", 45.46, 9.19, 1_371_000),
        new("Venice", "Italy", 45.44, 12.32, 254_000), new("Amsterdam", "Netherlands", 52.37, 4.90, 921_000),
        new("Brussels", "Belgium", 50.85, 4.35, 1_222_000), new("Zurich", "Switzerland", 47.38, 8.54, 421_000),
        new("Geneva", "Switzerland", 46.20, 6.14, 203_000), new("Vienna", "Austria", 48.21, 16.37, 1_931_000),
        new("Prague", "Czechia", 50.08, 14.44, 1_357_000), new("Warsaw", "Poland", 52.23, 21.01, 1_861_000),
        new("Stockholm", "Sweden", 59.33, 18.07, 984_000), new("Oslo", "Norway", 59.91, 10.75, 709_000),
        new("Copenhagen", "Denmark", 55.68, 12.57, 644_000), new("Helsinki", "Finland", 60.17, 24.94, 664_000),
        new("Athens", "Greece", 37.98, 23.73, 643_000), new("Istanbul", "Türkiye", 41.01, 28.98, 15_655_000),
        new("Cairo", "Egypt", 30.04, 31.24, 10_100_000), new("Lagos", "Nigeria", 6.52, 3.38, 15_388_000),
        new("Nairobi", "Kenya", -1.29, 36.82, 4_397_000), new("Cape Town", "South Africa", -33.92, 18.42, 4_772_000),
        new("Dubai", "United Arab Emirates", 25.20, 55.27, 3_604_000), new("Mumbai", "India", 19.08, 72.88, 12_478_000),
        new("Bangalore", "India", 12.97, 77.59, 8_443_000), new("Singapore", "Singapore", 1.35, 103.82, 5_637_000),
        new("Bangkok", "Thailand", 13.76, 100.50, 10_539_000), new("Jakarta", "Indonesia", -6.21, 106.85, 10_562_000),
        new("Hong Kong", "China", 22.32, 114.17, 7_413_000), new("Shanghai", "China", 31.23, 121.47, 24_870_000),
        new("Beijing", "China", 39.90, 116.41, 21_893_000), new("Seoul", "South Korea", 37.57, 126.98, 9_428_000),
        new("Tokyo", "Japan", 35.68, 139.69, 13_960_000), new("Osaka", "Japan", 34.69, 135.50, 2_752_000),
        new("Sydney", "Australia", -33.87, 151.21, 5_312_000), new("Melbourne", "Australia", -37.81, 144.96, 5_078_000),
        new("Auckland", "New Zealand", -36.85, 174.76, 1_657_000), new("Honolulu", "United States", 21.31, -157.86, 345_000),
    ];

    public static readonly string[] Departments = ["Engineering", "Sales", "Marketing", "Finance", "Support", "Operations", "Design", "Legal", "People"];

    public static readonly string[] Titles = ["Engineer", "Senior engineer", "Lead", "Manager", "Analyst", "Specialist", "Director", "Associate", "Consultant", "Coordinator"];

    public static readonly string[] Categories = ["Beverages", "Condiments", "Confections", "Dairy", "Grains", "Meat", "Produce", "Seafood"];

    public static readonly string[] Products =
    [
        "Chai", "Chang", "Aniseed Syrup", "Cajun Seasoning", "Gumbo Mix", "Boysenberry Spread", "Dried Pears", "Northwoods Cranberry Sauce",
        "Mishi Kobe Niku", "Ikura", "Queso Cabrales", "Queso Manchego", "Konbu", "Tofu", "Genen Shouyu", "Pavlova", "Alice Mutton",
        "Carnarvon Tigers", "Teatime Biscuits", "Sir Rodney's Marmalade", "Sir Rodney's Scones", "Gustaf's Knäckebröd", "Tunnbröd",
        "Guaraná Fantástica", "NuNuCa Nuß-Nougat-Creme", "Gumbär Gummibärchen", "Schoggi Schokolade", "Rössle Sauerkraut",
        "Thüringer Rostbratwurst", "Nord-Ost Matjeshering", "Gorgonzola Telino", "Mascarpone Fabioli", "Geitost", "Sasquatch Ale",
        "Steeleye Stout", "Inlagd Sill", "Gravad lax", "Côte de Blaye", "Chartreuse verte", "Boston Crab Meat", "Clam Chowder",
        "Singaporean Hokkien Fried Mee", "Ipoh Coffee", "Gula Malacca", "Rogede sild", "Spegesild", "Zaanse koeken", "Chocolade",
        "Maxilaku", "Valkoinen suklaa", "Manjimup Dried Apples", "Filo Mix", "Perth Pasties", "Tourtière", "Pâté chinois",
        "Gnocchi di nonna Alice", "Ravioli Angelo", "Escargots de Bourgogne", "Raclette Courdavault", "Camembert Pierrot",
        "Sirop d'érable", "Tarte au sucre", "Vegie-spread", "Wimmers gute Semmelknödel", "Louisiana Fiery Hot Pepper Sauce",
        "Louisiana Hot Spiced Okra", "Laughing Lumberjack Lager", "Scottish Longbreads", "Gudbrandsdalsost", "Outback Lager",
        "Flotemysost", "Mozzarella di Giovanni", "Röd Kaviar", "Longlife Tofu", "Rhönbräu Klosterbier", "Lakkalikööri",
        "Original Frankfurter grüne Soße",
    ];

    public static readonly string[] CompanyParts1 = ["Alpine", "Blue", "Bright", "Cedar", "Coastal", "Golden", "Green", "Harbor", "Iron", "Lunar", "Maple", "North", "Oak", "Pacific", "Quantum", "Red", "Silver", "Summit", "Urban", "Vertex"];

    public static readonly string[] CompanyParts2 = ["Analytics", "Bakery", "Brewing", "Cargo", "Dynamics", "Foods", "Grocers", "Holdings", "Imports", "Labs", "Logistics", "Markets", "Media", "Outfitters", "Partners", "Robotics", "Systems", "Textiles", "Trading", "Works"];

    public static readonly string[] Statuses = ["Open", "Shipped", "Delivered", "Overdue", "Cancelled"];

    public static readonly string[] Words =
    [
        "lorem", "ipsum", "dolor", "sit", "amet", "consectetur", "adipiscing", "elit", "sed", "do", "eiusmod", "tempor",
        "incididunt", "ut", "labore", "et", "dolore", "magna", "aliqua", "enim", "ad", "minim", "veniam", "quis", "nostrud",
        "exercitation", "ullamco", "laboris", "nisi", "aliquip", "ex", "ea", "commodo", "consequat", "duis", "aute", "irure",
        "in", "reprehenderit", "voluptate", "velit", "esse", "cillum", "fugiat", "nulla", "pariatur", "excepteur", "sint",
    ];

    public static string Company(Random random) => $"{Pick(random, CompanyParts1)} {Pick(random, CompanyParts2)}";

    public static T Pick<T>(Random random, IReadOnlyList<T> items) => items[random.Next(items.Count)];

    public static string Sentence(Random random, int minWords = 6, int maxWords = 16)
    {
        int count = random.Next(minWords, maxWords + 1);
        string text = string.Join(' ', Enumerable.Range(0, count).Select(_ => Pick(random, Words)));
        return char.ToUpperInvariant(text[0]) + text[1..] + ".";
    }

    /// <summary>The people of a company with <paramref name="count"/> employees, in a management tree (ManagerId).</summary>
    public static List<Person> People(int count, int seed = 1)
    {
        Random random = new(seed);
        List<Person> people = new(count);
        for (int i = 0; i < count; i++)
        {
            string first = Pick(random, FirstNames);
            string last = Pick(random, LastNames);
            City city = Pick(random, Cities);
            people.Add(new Person
            {
                Id = i + 1,
                FirstName = first,
                LastName = last,
                Email = $"{first}.{last}".ToLowerInvariant().Replace(" ", string.Empty, StringComparison.Ordinal).Replace("'", string.Empty, StringComparison.Ordinal) + "@example.com",
                City = city.Name,
                Country = city.Country,
                Department = i == 0 ? "Executive" : Departments[i % Departments.Length],
                Title = i == 0 ? "Chief executive officer" : Pick(random, Titles),
                ManagerId = i == 0 ? 0 : 1 + (i - 1) / 5,
                Salary = 40_000 + random.Next(0, 160) * 500,
                HireDate = new DateTime(2008, 1, 1).AddDays(random.Next(0, 6500)),
                Active = random.NextDouble() > 0.08,
                Rating = random.Next(1, 6),
            });
        }

        return people;
    }

    /// <summary>A table of orders: the large DataGridView (sorting, filtering, editing, validation).</summary>
    public static DataTable Orders(int count, int seed = 7)
    {
        Random random = new(seed);
        DataTable table = new("Orders");
        table.Columns.Add("OrderId", typeof(int));
        table.Columns.Add("Customer", typeof(string));
        table.Columns.Add("City", typeof(string));
        table.Columns.Add("Country", typeof(string));
        table.Columns.Add("Product", typeof(string));
        table.Columns.Add("Category", typeof(string));
        table.Columns.Add("Quantity", typeof(int));
        table.Columns.Add("UnitPrice", typeof(decimal));
        table.Columns.Add("Discount", typeof(double));
        table.Columns.Add("Total", typeof(decimal), "Quantity * UnitPrice * (1 - Discount)");
        table.Columns.Add("OrderDate", typeof(DateTime));
        table.Columns.Add("Status", typeof(string));
        table.Columns.Add("Priority", typeof(bool));
        table.PrimaryKey = [table.Columns["OrderId"]!];
        table.BeginLoadData();
        DateTime start = new(2025, 1, 1);
        for (int i = 0; i < count; i++)
        {
            City city = Pick(random, Cities);
            int product = random.Next(Products.Length);
            table.Rows.Add(
                10248 + i,
                Company(random),
                city.Name,
                city.Country,
                Products[product],
                Categories[product % Categories.Length],
                random.Next(1, 120),
                Math.Round((decimal)(2 + random.NextDouble() * 260), 2),
                random.Next(0, 5) * 0.05,
                null,
                start.AddDays(random.Next(0, 430)).AddMinutes(random.Next(0, 24 * 60)),
                Pick(random, Statuses),
                random.NextDouble() < 0.15);
        }

        table.EndLoadData();
        table.AcceptChanges();
        return table;
    }

    /// <summary>Monthly sales of the last <paramref name="months"/> months: a seasonal trend with noise.</summary>
    public static double[] MonthlySales(int months, int seed = 3, double baseline = 120)
    {
        Random random = new(seed);
        double[] values = new double[months];
        for (int i = 0; i < months; i++)
        {
            double season = Math.Sin((i % 12) / 12.0 * Math.PI * 2 - 1.2) * 18;
            values[i] = Math.Round(baseline + i * 1.6 + season + random.NextDouble() * 14 - 7, 1);
        }

        return values;
    }

    public static readonly string[] MonthNames = ["Jan", "Feb", "Mar", "Apr", "May", "Jun", "Jul", "Aug", "Sep", "Oct", "Nov", "Dec"];
}
