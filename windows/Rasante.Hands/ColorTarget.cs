using Rasante.Core;

namespace Rasante.Hands;

internal sealed class ColorTarget
{
    private const int LeastContrast = 40, SmallestSide = 5;
    private const double Reach = 22, ReachBySize = 0.8, MostUneven = 0.25;
    private const double EmptiestCircle = 0.61, FullestCircle = 0.9, EmptiestSquare = 0.91;

    private readonly ShapeName shape;

    public ColorTarget(ShapeName shape) => this.shape = shape;

    public static ColorTarget? Of(string name) => ShapeName.Of(name) is { } shape ? new(shape) : null;

    public Area? Locate(Picture picture, Area frame, Place near, double scale)
    {
        static double Middle(Area area) => area.X + area.Width / 2;
        Area[] close = [.. Areas(picture, frame).Where(area => double.Hypot(Middle(area) - near.X, area.Y + area.Height / 2 - near.Y) <= Math.Max(Reach * scale, area.Width * ReachBySize)).OrderBy(Middle)];
        return close switch
        {
            [var only] => only,
            [var first, .., var last] when shape.Side != 0 => shape.Side < 0 ? first : last,
            _ => null,
        };
    }

    public List<Area> Areas(Picture picture, Area frame)
    {
        int width = picture.Width, height = picture.Height;
        double across = frame.Width / width, down = frame.Height / height;
        var isWanted = Mask(picture.Pixels, width * height);
        List<Area> found = [];
        Stack<int> next = new();
        void Take(int at)
        {
            if (!isWanted[at]) return;
            isWanted[at] = false;
            next.Push(at);
        }
        for (var start = 0; start < isWanted.Length; start++)
        {
            if (!isWanted[start]) continue;
            int count = 0, left = width, top = height, right = 0, bottom = 0;
            Take(start);
            while (next.TryPop(out var at))
            {
                count++;
                var (y, x) = Math.DivRem(at, width);
                (left, top, right, bottom) = (Math.Min(left, x), Math.Min(top, y), Math.Max(right, x), Math.Max(bottom, y));
                if (x > 0) Take(at - 1);
                if (x + 1 < width) Take(at + 1);
                if (y > 0) Take(at - width);
                if (y + 1 < height) Take(at + width);
            }
            int wide = right - left + 1, tall = bottom - top + 1;
            if (Math.Min(wide, tall) < SmallestSide || left == 0 || top == 0 || right + 1 == width || bottom + 1 == height) continue;
            Area area = new(frame.X + left * across, frame.Y + top * down, wide * across, tall * down);
            if (Math.Abs(area.Width - area.Height) <= area.Width * MostUneven && IsFilled((double)count / (wide * tall))) found.Add(area);
        }
        return found;
    }

    private bool IsFilled(double share) => shape.Form == ShapeForm.Circle ? share is >= EmptiestCircle and <= FullestCircle : share > EmptiestSquare;

    private bool[] Mask(byte[] pixels, int count)
    {
        var wanted = shape.Color switch { ShapeColor.Blue => 0, ShapeColor.Green => 1, _ => 2 };
        int first = (wanted + 1) % 3, second = (wanted + 2) % 3;
        var mask = new bool[count];
        for (int index = 0, at = 0; index < count; index++, at += 4) mask[index] = pixels[at + wanted] > Math.Max(pixels[at + first], pixels[at + second]) + LeastContrast;
        return mask;
    }
}
