using Microsoft.Extensions.Logging;
using MongoDB.Driver;
using MongoLab.Core.Abstractions;
using MongoLab.Core.Models;
using ReactiveUI;
using System;
using System.Collections.ObjectModel;
using System.Reactive;
using System.Reactive.Disposables;
using System.Reactive.Linq;
using System.Threading.Tasks;
using Avalonia.Threading;
using MongoLab.Desktop.Logging;

namespace MongoLab.Desktop.ViewModels;

public sealed class MainWindowViewModel : ReactiveObject, IDisposable
{
    private readonly IBookRepository _repo;
    private readonly ILogger<MainWindowViewModel> _log;
    private readonly CompositeDisposable _disposables = new();

    private string _searchText = "";
    private string _genre = "Все жанры";
    private string _sortOption = "По названию";
    private int _page = 1;
    private int _pageSize = 10;
    private long _total;
    private string _status = "Готово";
    private bool _isLoading;
    private Book? _selectedBook;

    private readonly ObservableAsPropertyHelper<string> _pageInfo;

    public MainWindowViewModel(IBookRepository repo, BookEditorViewModel editor,
        ILogger<MainWindowViewModel> log)
    {
        _repo = repo;
        Editor = editor;
        _log = log;

        var hasSelection = this.WhenAnyValue(x => x.SelectedBook).Select(b => b is not null);
        var canPrev = this.WhenAnyValue(x => x.Page).Select(p => p > 1);
        var canNext = this.WhenAnyValue(x => x.Page, x => x.PageSize, x => x.Total,
            (p, s, t) => (long)p * s < t);

        LoadCommand = ReactiveCommand.CreateFromTask(LoadAsync);
        ResetAndLoadCommand = ReactiveCommand.CreateFromTask(ResetAndLoadAsync);
        PrevPageCommand = ReactiveCommand.CreateFromTask(() => GoToPageAsync(Page - 1), canPrev);
        NextPageCommand = ReactiveCommand.CreateFromTask(() => GoToPageAsync(Page + 1), canNext);
        NewBookCommand = ReactiveCommand.Create(() => Editor.LoadNew());
        EditBookCommand = ReactiveCommand.Create(() => Editor.Load(SelectedBook), hasSelection);
        DeleteCommand = ReactiveCommand.CreateFromTask(DeleteAsync, hasSelection);
        ToggleStockCommand = ReactiveCommand.CreateFromTask(ToggleStockAsync, hasSelection);

        _pageInfo = this.WhenAnyValue(x => x.Page, x => x.PageSize, x => x.Total,
            (p, s, t) => $"Страница {p} из {Math.Max(1, (int)Math.Ceiling((double)t / s))}")
            .ToProperty(this, x => x.PageInfo);

        this.WhenAnyValue(x => x.SearchText)
            .Skip(1)
            .Throttle(TimeSpan.FromMilliseconds(350), RxApp.TaskpoolScheduler)
            .ObserveOn(RxApp.MainThreadScheduler)
            .Select(_ => Unit.Default)
            .InvokeCommand(ResetAndLoadCommand)
            .DisposeWith(_disposables);

        this.WhenAnyValue(x => x.Genre, x => x.SortOption)
            .Skip(1)
            .Select(_ => Unit.Default)
            .InvokeCommand(ResetAndLoadCommand)
            .DisposeWith(_disposables);

        Action<string> onLog = line =>
        {
            Dispatcher.UIThread.Post(() =>
            {
                LogLines.Add(line);
                while (LogLines.Count > 500) LogLines.RemoveAt(0);
            });
        };
        UiLogTarget.MessageWritten += onLog;
        Disposable.Create(() => UiLogTarget.MessageWritten -= onLog).DisposeWith(_disposables);

        Editor.SaveCommand
            .Where(book => book is not null)
            .Subscribe(book =>
            {
                try { _ = SaveBookAsync(book!); }
                catch (Exception ex) { _log.LogError(ex, "SaveBook необработанная ошибка"); }
            })
            .DisposeWith(_disposables);

        _log.LogInformation("MainWindowViewModel создана");
    }

    public ObservableCollection<Book> Books { get; } = new();
    public ObservableCollection<string> LogLines { get; } = new();
    public ObservableCollection<string> Genres { get; } = new()
        { "Все жанры", "роман", "классика", "фантастика", "фэнтези", "мистика", "детская" };
    public ObservableCollection<string> SortOptions { get; } = new()
        { "По названию", "По году (новые)", "По цене (дорогие)" };

    public BookEditorViewModel Editor { get; }

    public ReactiveCommand<Unit, Unit> LoadCommand { get; }
    public ReactiveCommand<Unit, Unit> ResetAndLoadCommand { get; }
    public ReactiveCommand<Unit, Unit> PrevPageCommand { get; }
    public ReactiveCommand<Unit, Unit> NextPageCommand { get; }
    public ReactiveCommand<Unit, Unit> NewBookCommand { get; }
    public ReactiveCommand<Unit, Unit> EditBookCommand { get; }
    public ReactiveCommand<Unit, Unit> DeleteCommand { get; }
    public ReactiveCommand<Unit, Unit> ToggleStockCommand { get; }

    public string SearchText { get => _searchText; set => this.RaiseAndSetIfChanged(ref _searchText, value); }
    public string Genre { get => _genre; set => this.RaiseAndSetIfChanged(ref _genre, value); }
    public string SortOption { get => _sortOption; set => this.RaiseAndSetIfChanged(ref _sortOption, value); }
    public int Page { get => _page; private set => this.RaiseAndSetIfChanged(ref _page, value); }
    public int PageSize { get => _pageSize; private set => this.RaiseAndSetIfChanged(ref _pageSize, value); }
    public long Total { get => _total; private set => this.RaiseAndSetIfChanged(ref _total, value); }
    public string Status { get => _status; private set => this.RaiseAndSetIfChanged(ref _status, value); }
    public bool IsLoading { get => _isLoading; private set => this.RaiseAndSetIfChanged(ref _isLoading, value); }
    public Book? SelectedBook { get => _selectedBook; set => this.RaiseAndSetIfChanged(ref _selectedBook, value); }
    public string PageInfo => _pageInfo.Value;

    public async Task InitializeAsync()
    {
        try
        {
            IsLoading = true;
            await _repo.EnsureIndexesAsync();
            await _repo.SeedIfEmptyAsync();
            await LoadAsync();
        }
        catch (Exception ex)
        {
            Status = $"Не удалось инициализировать: {ex.Message}";
            _log.LogError(ex, "Инициализация приложения не удалась");
        }
        finally { IsLoading = false; }
    }

    private BookQuery CurrentQuery => new()
    {
        Search = SearchText,
        Genre = Genre == "Все жанры" ? null : Genre,
        Page = Page,
        PageSize = PageSize,
        Sort = SortOption switch
        {
            "По году (новые)" => BookSort.YearDesc,
            "По цене (дорогие)" => BookSort.PriceDesc,
            _ => BookSort.TitleAsc
        }
    };

    private async Task ResetAndLoadAsync()
    {
        Page = 1;
        await LoadAsync();
    }

    private async Task GoToPageAsync(int page)
    {
        Page = Math.Max(1, page);
        await LoadAsync();
    }

    private async Task LoadAsync()
    {
        try
        {
            IsLoading = true;
            var query = CurrentQuery;

            Total = await _repo.CountAsync(query);
            var items = await _repo.GetPageAsync(query);

            Books.Clear();
            foreach (var book in items) Books.Add(book);
            SelectedBook = null;

            Status = BuildStatus(items.Count, Total);
        }
        catch (MongoConnectionException ex)
        {
            Status = "Нет связи с MongoDB. Проверьте docker compose up -d";
            _log.LogError(ex, "Load: сервер недоступен");
        }
        catch (Exception ex)
        {
            Status = $"Ошибка загрузки: {ex.Message}";
            _log.LogError(ex, "Load failed");
        }
        finally { IsLoading = false; }
    }

    private static string BuildStatus(int shown, long total) =>
        shown == 0 ? $"Ничего не найдено (всего {total})" : $"Показано {shown} из {total}";

    private async Task SaveBookAsync(Book book)
    {
        try
        {
            IsLoading = true;
            if (string.IsNullOrEmpty(book.Id))
            {
                var id = await _repo.CreateAsync(book);
                Status = $"Добавлена книга «{book.Title}» (id {id})";
            }
            else
            {
                var ok = await _repo.UpdateAsync(book);
                Status = ok ? $"Сохранено: «{book.Title}»" : "Книга не найдена — возможно, удалена";
            }
            Editor.Close();
            await LoadAsync();
        }
        catch (BookAlreadyExistsException ex)
        {
            Editor.ShowError(ex.Message);
            _log.LogWarning("Конфликт при сохранении: {Message}", ex.Message);
        }
        catch (Exception ex)
        {
            Editor.ShowError("Не удалось сохранить: " + ex.Message);
            _log.LogError(ex, "SaveBook failed");
        }
        finally { IsLoading = false; }
    }

    private async Task DeleteAsync()
    {
        if (SelectedBook is null) return;
        try
        {
            IsLoading = true;
            var title = SelectedBook.Title;
            var ok = await _repo.DeleteAsync(SelectedBook.Id!);
            Status = ok ? $"Удалена «{title}»" : "Документ уже удалён";
            await LoadAsync();
        }
        catch (Exception ex)
        {
            Status = $"Ошибка удаления: {ex.Message}";
            _log.LogError(ex, "Delete failed");
        }
        finally { IsLoading = false; }
    }

    private async Task ToggleStockAsync()
    {
        if (SelectedBook is null) return;
        try
        {
            IsLoading = true;
            var updated = await _repo.SetInStockAsync(SelectedBook.Id!, !SelectedBook.InStock);
            Status = updated is null
                ? "Книга не найдена"
                : $"«{updated.Title}»: в наличии — {updated.InStockText}";
            await LoadAsync();
        }
        catch (Exception ex)
        {
            Status = $"Ошибка изменения наличия: {ex.Message}";
            _log.LogError(ex, "ToggleStock failed");
        }
        finally { IsLoading = false; }
    }

    public void Dispose()
    {
        _disposables.Dispose();
        _pageInfo.Dispose();
    }
}
