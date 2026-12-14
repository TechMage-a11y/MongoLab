using Microsoft.Extensions.Logging;
using MongoLab.Core.Models;
using ReactiveUI;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reactive;

namespace MongoLab.Desktop.ViewModels;

public sealed class BookEditorViewModel : ReactiveObject
{
    private readonly ILogger<BookEditorViewModel> _log;
    private Book? _original;

    private bool _isVisible;
    private string _title = "";
    private string _author = "";
    private string _yearText = "";
    private string _priceText = "";
    private string _genresText = "";
    private bool _inStock = true;
    private string _error = "";

    public BookEditorViewModel(ILogger<BookEditorViewModel> log)
    {
        _log = log;
        CancelCommand = ReactiveCommand.Create(Close);

        var canSave = this.WhenAnyValue(x => x.Title, x => x.Author,
            (title, author) => !string.IsNullOrWhiteSpace(title) && !string.IsNullOrWhiteSpace(author));

        SaveCommand = ReactiveCommand.Create(BuildBook, canSave);
    }

    public ReactiveCommand<Unit, Book?> SaveCommand { get; }
    public ReactiveCommand<Unit, Unit> CancelCommand { get; }

    public string Header => _original is null ? "Новая книга" : "Редактирование книги";
    public bool HasError => !string.IsNullOrWhiteSpace(Error);

    public bool IsVisible { get => _isVisible; private set => this.RaiseAndSetIfChanged(ref _isVisible, value); }
    public string Title { get => _title; set => this.RaiseAndSetIfChanged(ref _title, value); }
    public string Author { get => _author; set => this.RaiseAndSetIfChanged(ref _author, value); }
    public string YearText { get => _yearText; set => this.RaiseAndSetIfChanged(ref _yearText, value); }
    public string PriceText { get => _priceText; set => this.RaiseAndSetIfChanged(ref _priceText, value); }
    public string GenresText { get => _genresText; set => this.RaiseAndSetIfChanged(ref _genresText, value); }
    public bool InStock { get => _inStock; set => this.RaiseAndSetIfChanged(ref _inStock, value); }

    public string Error
    {
        get => _error;
        private set
        {
            this.RaiseAndSetIfChanged(ref _error, value);
            this.RaisePropertyChanged(nameof(HasError));
        }
    }

    public void LoadNew() => Load(null);

    public void Load(Book? book)
    {
        _original = book;
        Title = book?.Title ?? "";
        Author = book?.Author ?? "";
        YearText = (book?.Year ?? DateTime.Now.Year).ToString(CultureInfo.InvariantCulture);
        PriceText = (book?.Price ?? 0).ToString("0.##", CultureInfo.CurrentCulture);
        GenresText = string.Join(", ", book?.Genres ?? new List<string>());
        InStock = book?.InStock ?? true;
        Error = "";
        IsVisible = true;
        this.RaisePropertyChanged(nameof(Header));
        _log.LogDebug("Редактор открыт: mode={Mode}", _original is null ? "new" : "edit");
    }

    public void ShowError(string message) => Error = message;

    public void Close()
    {
        IsVisible = false;
        Error = "";
        _original = null;
    }

    private Book? BuildBook()
    {
        if (!int.TryParse(YearText, NumberStyles.Integer, CultureInfo.CurrentCulture, out var year)
            || year < 0 || year > 2100)
        {
            Error = "Год должен быть целым числом от 0 до 2100";
            return null;
        }

        var normalized = PriceText.Replace(',', '.');
        if (!double.TryParse(normalized, NumberStyles.Any, CultureInfo.InvariantCulture, out var price)
            || price < 0)
        {
            Error = "Цена должна быть неотрицательным числом, например 890.50";
            return null;
        }

        Error = "";

        return new Book
        {
            Id = _original?.Id,
            Title = Title.Trim(),
            Author = Author.Trim(),
            Year = year,
            Price = price,
            InStock = InStock,
            Genres = GenresText
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Distinct()
                .ToList(),
            AddedAt = _original?.AddedAt ?? DateTime.UtcNow
        };
    }
}
