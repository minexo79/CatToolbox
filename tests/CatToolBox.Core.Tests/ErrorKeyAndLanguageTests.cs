using Microsoft.Extensions.Time.Testing;
using CatToolBox.Core.Abstractions;
using CatToolBox.Core.Entities;
using CatToolBox.Core.Enums;
using CatToolBox.Core.Services;

namespace CatToolBox.Core.Tests;

public sealed class ErrorKeyAndLanguageTests
{
    private readonly FakeTimeProvider _clock = new();

    [Fact]
    public async Task TC_CORE_ERR_01_Title_errors_carry_a_key_and_arguments()
    {
        var todos = new TodoService(new InMemoryTodoRepository(), _clock);

        var blank = await Assert.ThrowsAsync<CatToolBoxValidationException>(() => todos.CreateAsync(new NewTodo(" ")));
        Assert.Equal("Err.TitleBlank", blank.Key);

        var tooLong = await Assert.ThrowsAsync<CatToolBoxValidationException>(
            () => todos.CreateAsync(new NewTodo(new string('x', TodoService.MaxTitleLength + 1))));
        Assert.Equal("Err.TitleTooLong", tooLong.Key);
        Assert.Equal([TodoService.MaxTitleLength], tooLong.Args);
        Assert.Contains("200", tooLong.Message); // English fallback text
    }

    [Fact]
    public async Task TC_CORE_ERR_01_Category_errors_carry_keys()
    {
        var categories = new CategoryService(new InMemoryCategoryRepository());
        await categories.AddAsync("A");

        var blank = await Assert.ThrowsAsync<CatToolBoxValidationException>(() => categories.AddAsync(" "));
        var duplicate = await Assert.ThrowsAsync<CatToolBoxValidationException>(() => categories.AddAsync("a"));
        var colour = await Assert.ThrowsAsync<CatToolBoxValidationException>(() => categories.AddAsync("B", "red"));
        var missing = await Assert.ThrowsAsync<CatToolBoxNotFoundException>(() => categories.UpdateAsync(Guid.NewGuid(), "C", "#112233"));

        Assert.Equal("Err.CategoryNameBlank", blank.Key);
        Assert.Equal("Err.CategoryNameDuplicate", duplicate.Key);
        Assert.Equal("Err.ColorInvalid", colour.Key);
        Assert.Equal("Err.CategoryNotFound", missing.Key);
    }

    [Theory]
    [InlineData("zh-TW")]
    [InlineData("en")]
    public void TC_CORE_SET_01_Supported_languages_are_kept(string language)
    {
        Assert.Equal(language, new AppSettings { Language = language }.Normalize().Language);
    }

    [Theory]
    [InlineData("fr")]
    [InlineData("")]
    [InlineData("EN")]
    public void TC_CORE_SET_01_Unsupported_language_falls_back_to_the_default(string language)
    {
        Assert.Equal(AppLanguages.Default, new AppSettings { Language = language }.Normalize().Language);
    }

    [Fact]
    public void TC_CORE_SET_01_Default_language_is_one_of_the_supported_ones()
    {
        Assert.Contains(AppLanguages.Default, AppLanguages.Supported);
    }
}
