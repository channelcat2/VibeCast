using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using VibeCast.Core;
using Xunit;

namespace VibeCast.Tests;

public sealed class QuickPackageTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("vibecast-quick").FullName;
    private string At(string name) => Path.Combine(_folder, name);
    public void Dispose() => Directory.Delete(_folder, true);

    private string Zip(string name, params (string Name, string Text)[] files)
    {
        using var zip = ZipFile.Open(At(name), ZipArchiveMode.Create);
        foreach (var (file, text) in files)
        {
            using var to = zip.CreateEntry(file).Open();
            to.Write(Encoding.UTF8.GetBytes(text));
        }
        return At(name);
    }

    private static string Sum(string name, string text) => $"\ufeff{Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(text)))} {name}.shasum {Encoding.UTF8.GetByteCount(text)}";

    private static string Long(string what) => string.Join('\n', Enumerable.Range(0, 5000).Select(i => $"{what} {i}"));

    private string Old() => Zip("old", ("a.nuspec", "1"), ("lib/same.dll", Long("same")), ("lib/changed.dll", Long("before")), ("lib/gone.dll", "gone"));

    private string Changes() => Zip("changes", ("a.nuspec", "2"), ("lib/same.dll.diff", ""), ("lib/same.dll.shasum", ""),
        ("lib/changed.dll.zsdiff", "how"), ("lib/changed.dll.shasum", Sum("changed.dll", Long("after"))), ("lib/new.dll", "new"));

    /// <summary>Stands in for the real way to apply a difference.</summary>
    private static Func<byte[], byte[], byte[]> To(string made) => (old, how) =>
    {
        Assert.Equal((Long("before"), "how"), (Encoding.UTF8.GetString(old), Encoding.UTF8.GetString(how)));
        return Encoding.UTF8.GetBytes(made);
    };

    private Dictionary<string, string> Result()
    {
        using var zip = ZipFile.OpenRead(At("result"));
        return zip.Entries.ToDictionary(e => e.FullName, e => { using var from = new StreamReader(e.Open()); return from.ReadToEnd(); });
    }

    [Fact]
    public void All_of_the_new_version_is_there_and_nothing_else()
    {
        QuickPackage.Build(Old(), [Changes()], At("result"), To(Long("after")));
        Assert.Equal(new() { ["a.nuspec"] = "2", ["lib/same.dll"] = Long("same"), ["lib/changed.dll"] = Long("after"), ["lib/new.dll"] = "new" }, Result());
        // It is what the next update starts from.
        File.Move(At("result"), At("installed"));
        QuickPackage.Build(At("installed"), [Zip("next", ("a.nuspec", "3"), ("lib/same.dll.diff", ""), ("lib/changed.dll.diff", ""), ("lib/new.dll.diff", ""))], At("result"), To(""));
        Assert.Equal(("3", Long("after"), 4), (Result()["a.nuspec"], Result()["lib/changed.dll"], Result().Count));
    }

    [Fact]
    public void Several_versions_at_once()
    {
        var next = Zip("next", ("a.nuspec", "3"), ("lib/changed.dll.zsdiff", "again"), ("lib/changed.dll.shasum", Sum("changed.dll", "last")), ("lib/new.dll.diff", ""), ("lib/new.dll.shasum", ""));
        QuickPackage.Build(Old(), [Changes(), next], At("result"), (old, how) =>
            Encoding.UTF8.GetString(how) == "again" ? Encoding.UTF8.GetString(old) == Long("after") ? "last"u8.ToArray() : [] : To(Long("after"))(old, how));
        Assert.Equal(new() { ["a.nuspec"] = "3", ["lib/changed.dll"] = "last", ["lib/new.dll"] = "new" }, Result());
    }

    [Fact]
    public void A_file_that_did_not_become_what_it_should_is_refused()
    {
        Assert.Throws<InvalidDataException>(() => QuickPackage.Build(Old(), [Changes()], At("result"), To(Long("aftes"))));
        Assert.False(File.Exists(At("result")));
    }

    [Fact]
    public void Damage_in_the_installed_package_is_noticed()
    {
        var old = Old();
        var bytes = File.ReadAllBytes(old);
        // In the middle of the file that would only be copied.
        long at; using (var zip = ZipFile.OpenRead(old)) at = zip.Entries[0].CompressedLength + 60 + zip.GetEntry("lib/same.dll")!.CompressedLength / 2;
        bytes[at] ^= 0x55;
        File.WriteAllBytes(old, bytes);
        Assert.ThrowsAny<Exception>(() => QuickPackage.Build(old, [Changes()], At("result"), To(Long("after"))));
        Assert.False(File.Exists(At("result")));
    }

    [Fact]
    public void A_file_that_is_nowhere_is_refused()
    {
        var old = Zip("old", ("a.nuspec", "1"), ("lib/changed.dll", Long("before")));
        Assert.Throws<InvalidDataException>(() => QuickPackage.Build(old, [Changes()], At("result"), To(Long("after"))));
    }

    /// <summary>As with 0.1.325, which was withdrawn: the changes were made for another version than the one that is installed, or that one is damaged.</summary>
    [Fact]
    public void The_result_holds_what_the_new_version_should()
    {
        const string list = "lib/app/files.sha256";
        static string Line(string name, string text) => $"{Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)))} {name}\r\n";
        string New(string name, string sums) => Zip(name, ("a.nuspec", "2"), ("lib/app/same.dll.diff", ""), ("lib/app/new.dll", "new"), (list, sums));
        var good = Zip("good", ("a.nuspec", "1"), ("lib/app/same.dll", Long("same")));
        var zeros = Zip("zeros", ("a.nuspec", "1"), ("lib/app/same.dll", new string('\0', Long("same").Length)));
        var changes = New("new", Line("same.dll", Long("same")) + Line("new.dll", "new"));
        QuickPackage.Build(good, [changes], At("result"), To(""));
        Assert.Equal(Long("same"), Result()["lib/app/same.dll"]);
        File.Delete(At("result"));
        Assert.Throws<InvalidDataException>(() => QuickPackage.Build(zeros, [changes], At("result"), To("")));
        Assert.Throws<InvalidDataException>(() => QuickPackage.Build(good, [New("less", Line("same.dll", Long("same")) + Line("gone.dll", "gone"))], At("result"), To("")));
        Assert.False(File.Exists(At("result")));
    }

    [Fact]
    public void A_cut_off_package_is_refused()
    {
        var old = Old();
        File.WriteAllBytes(old, File.ReadAllBytes(old)[..^40]);
        Assert.ThrowsAny<Exception>(() => QuickPackage.Build(old, [Changes()], At("result"), To(Long("after"))));
    }
}
