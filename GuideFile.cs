using System.Text.Json.Serialization;
using System.Windows.Media.Imaging;

sealed record GuideBlock(string Kind, string Text, byte[]? Image = null)
{
    [JsonIgnore] public BitmapSource? Preview { get; set; }
}

sealed record GuideFile(int Version, string Title, long PlaceId, List<GuideBlock> Blocks)
{
    public const int MaxBlocks = 40, MaxImages = 4, ImageLimit = 3 * 1024 * 1024, FileLimit = 9 * 1024 * 1024;
    static readonly JsonSerializerOptions format = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase, WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        MaxDepth = 8, AllowDuplicateProperties = false,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    public static GuideFile Parse(string json)
    {
        try
        {
            var page = JsonSerializer.Deserialize<GuideFile>(json, format) ?? throw new InvalidDataException("Empty guide.");
            page.Validate();
            return page;
        }
        catch (JsonException) { throw new InvalidDataException("Invalid guide file. Choose a ConBlox guide in JSON format."); }
    }

    public static GuideFile Open(string path)
    {
        using var stream = File.OpenRead(path);
        if (stream.Length > FileLimit) throw new InvalidDataException("Choose a guide up to 9 MB.");
        using var reader = new StreamReader(stream);
        return Parse(reader.ReadToEnd());
    }

    public string Encode()
    {
        Validate();
        var json = JsonSerializer.Serialize(this, format);
        if (System.Text.Encoding.UTF8.GetByteCount(json) > FileLimit) throw new InvalidDataException("Guide exceeds 9 MB. Remove an image.");
        return json;
    }

    public void Export(string path)
    {
        string json = Encode(), tmp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try { File.WriteAllText(tmp, json); File.Move(tmp, path, true); }
        finally { if (File.Exists(tmp)) File.Delete(tmp); }
    }

    public void Validate()
    {
        if (Version != 1) throw new InvalidDataException("Unsupported guide version.");
        if (string.IsNullOrWhiteSpace(Title) || Title.Length > 80 || Title.Any(char.IsControl))
            throw new InvalidDataException("Give your guide a title of 1–80 characters.");
        if (PlaceId < 0) throw new InvalidDataException("Use a numeric Place ID or leave it blank for all games.");
        if (Blocks == null || Blocks.Count is 0 or > MaxBlocks) throw new InvalidDataException("Add 1–40 blocks.");
        int images = 0, bytes = 0;
        foreach (var b in Blocks)
        {
            if (b == null || b.Kind is not ("heading" or "tip" or "task" or "image"))
                throw new InvalidDataException("Unknown block type.");
            if (b.Text == null || b.Text.Length > 2000 || b.Text.Contains('\0') || (b.Kind != "image" && string.IsNullOrWhiteSpace(b.Text)))
                throw new InvalidDataException("Complete each text block with 1–2,000 characters.");
            if (b.Kind == "image")
            {
                if (b.Image == null || b.Image.Length > ImageLimit || ++images > MaxImages || (bytes += b.Image.Length) > 6 * 1024 * 1024)
                    throw new InvalidDataException("Use up to 4 images, 3 MB each and 6 MB in total.");
                b.Preview ??= PageImage.Decode(b.Image, 1200);
            }
            else if (b.Image != null) throw new InvalidDataException("Only image blocks can contain artwork.");
        }
    }

    public static GuideFile Example()
    {
        using var stream = typeof(GuideFile).Assembly.GetManifestResourceStream("BeeSwarmGuide")!;
        using var reader = new StreamReader(stream);
        return Parse(reader.ReadToEnd());
    }
}

static class PageImage
{
    // WPF's image source converter can resolve paths and URLs. Only accept bytes here.
    public static BitmapSource Decode(byte[] data, int maxEdge)
    {
        try
        {
            ReadOnlySpan<byte> raw = data;
            bool png = raw.StartsWith(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 });
            if (!png && !raw.StartsWith(new byte[] { 255, 216, 255 })) throw new InvalidDataException();
            using var input = new MemoryStream(data, false);
            var header = BitmapFrame.Create(input, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None);
            int w = header.PixelWidth, h = header.PixelHeight;
            if (w is < 1 or > 8192 || h is < 1 or > 8192 || (long)w * h > 24_000_000)
                throw new InvalidDataException();
            input.Position = 0;
            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
            bitmap.StreamSource = input;
            if (w >= h && w > maxEdge) bitmap.DecodePixelWidth = maxEdge;
            if (h > w && h > maxEdge) bitmap.DecodePixelHeight = maxEdge;
            bitmap.EndInit();
            bitmap.Freeze();
            return bitmap;
        }
        catch (Exception e) { throw new InvalidDataException("Use a valid PNG or JPEG up to 24 MP and 8,192 px per side.", e); }
    }

    public static GuideBlock FromDisk(string path)
    {
        using var stream = File.OpenRead(path);
        if (stream.Length > GuideFile.ImageLimit) throw new InvalidDataException("Choose a PNG or JPEG up to 3 MB.");
        var data = new byte[(int)stream.Length];
        stream.ReadExactly(data);
        return new("image", "", data) { Preview = Decode(data, 1200) };
    }
}
