using Opdsy.Server.Admin.Uploads;

namespace Opdsy.Server.Host.Tests;

public sealed class ContentSnifferTests
{
    [Theory]
    [InlineData(".epub", new byte[] { 0x50, 0x4B, 0x03, 0x04, 0x14 }, true)]
    [InlineData(".epub", new byte[] { 0x25, 0x50, 0x44, 0x46, 0x2D }, false)]
    [InlineData(".pdf", new byte[] { 0x0A, 0x25, 0x50, 0x44, 0x46, 0x2D }, true)]
    [InlineData(".fb2", new byte[] { 0xEF, 0xBB, 0xBF, 0x20, 0x3C, 0x3F }, true)]
    [InlineData(".fb2", new byte[] { 0x7B, 0x7D }, false)]
    [InlineData(".txt", new byte[] { 0x68, 0x00, 0x69 }, false)]
    [InlineData(".mp3", new byte[] { 0xFF, 0xFB, 0x90 }, true)]
    [InlineData(".flac", new byte[] { 0x4F, 0x67, 0x67, 0x53 }, false)]
    [InlineData(".exe", new byte[] { 0x4D, 0x5A }, false)]
    public void Content_must_match_the_extension(string extension, byte[] header, bool expected) =>
        Assert.Equal(expected, ContentSniffer.Matches(extension, header));

    [Fact]
    public void Mobipocket_and_tar_signatures_are_read_at_their_offsets()
    {
        var mobi = new byte[100];
        "BOOKMOBI"u8.CopyTo(mobi.AsSpan(60));
        var tar = new byte[300];
        "ustar"u8.CopyTo(tar.AsSpan(257));

        Assert.True(ContentSniffer.Matches(".azw3", mobi));
        Assert.True(ContentSniffer.Matches(".cbt", tar));
        Assert.False(ContentSniffer.Matches(".cbt", mobi));
    }

    [Theory]
    [InlineData("../../etc/passwd.epub", "passwd.epub")]
    [InlineData(@"C:\books\Dune.EPUB", "Dune.epub")]
    [InlineData("a:b*c?.pdf", "a_b_c_.pdf")]
    [InlineData("noextension", null)]
    [InlineData("../", null)]
    public void Upload_names_are_reduced_to_a_safe_leaf(string original, string? expected) =>
        Assert.Equal(expected, UploadService.SafeName(original));
}
