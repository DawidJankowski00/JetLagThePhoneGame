using TransitGames.Core.Geography;

namespace TransitGames.Geo.Weather;

/// <summary>What weather questions compare.</summary>
public enum WeatherValue
{
    Temperature,
    Humidity,
    Wind,
    Clouds,
    Pressure,
}

/// <summary>
/// One weather value over a game area, as a grid of rows from south to north. Between the points it is interpolated
/// in steps (<see cref="Steps"/> per cell), so that "where is it more than here" has one exact answer on every phone.
/// </summary>
public sealed record WeatherGrid(double South, double West, double North, double East, int Rows, int Columns, IReadOnlyList<double> Values)
{
    public const int Steps = 4;

    private int Tiles(int points) => (points - 1) * Steps;

    /// <summary>The value at a place; beyond the grid, that of its edge.</summary>
    public double ValueAt(GeoPoint point) => TileValue(
        Tile((point.Latitude - South) / (North - South), Tiles(Rows)),
        Tile((point.Longitude - West) / (East - West), Tiles(Columns)));

    /// <summary>Strips (south, west, north, east) that together cover everything above <paramref name="limit"/>; those at the edge reach <paramref name="margin"/> degrees further.</summary>
    public IEnumerable<(double South, double West, double North, double East)> Above(double limit, double margin)
    {
        var (rows, columns) = (Tiles(Rows), Tiles(Columns));
        double Latitude(int row) => row == 0 ? South - margin : row == rows ? North + margin : South + (North - South) * row / rows;
        double Longitude(int column) => column == 0 ? West - margin : column == columns ? East + margin : West + (East - West) * column / columns;
        for (var row = 0; row < rows; row++)
        {
            for (var column = 0; column < columns; column++)
            {
                if (TileValue(row, column) > limit)
                {
                    yield return (Latitude(row), Longitude(column), Latitude(row + 1), Longitude(column + 1));
                }
            }
        }
    }

    private static int Tile(double share, int count) => Math.Clamp((int)Math.Floor(share * count), 0, count - 1);

    private double TileValue(int row, int column)
    {
        var (y, x) = ((row + 0.5) / Steps, (column + 0.5) / Steps);
        var (r, c) = ((int)y, (int)x);
        var (dy, dx) = (y - r, x - c);
        double At(int rr, int cc) => Values[rr * Columns + cc];
        return (At(r, c) * (1 - dx) + At(r, c + 1) * dx) * (1 - dy) + (At(r + 1, c) * (1 - dx) + At(r + 1, c + 1) * dx) * dy;
    }
}
