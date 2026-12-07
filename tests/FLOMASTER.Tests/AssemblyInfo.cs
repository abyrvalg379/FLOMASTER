using Xunit;

// ThemeManager — статический словарь тем, который читают VM-тесты в конструкторе:
// параллельные коллекции давали бы гонку на ThemeOrder. Тесты быстрые (~300мс) —
// параллелизм не нужен.
[assembly: CollectionBehavior(DisableTestParallelization = true)]
