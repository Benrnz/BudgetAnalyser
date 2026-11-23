using System.ComponentModel;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Windows.Data;
using BudgetAnalyser.Engine;
using BudgetAnalyser.Engine.Budget;
using BudgetAnalyser.Engine.Services;
using BudgetAnalyser.ShellDialog;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using Rees.Wpf;
using Rees.Wpf.Contracts;

namespace BudgetAnalyser.Budget;

[AutoRegisterWithIoC(SingleInstance = true)]
// ReSharper disable once ClassNeverInstantiated.Global
public partial class TopBudgetController : ControllerBase, IShowableController
{
    private const string CloseBudgetMenuName = "Close _Budget";
    private const string EditBudgetMenuName = "Edit Current _Budget";
    private readonly IApplicationDatabaseFacade applicationDatabaseService;
    private readonly IUserInputBox inputBox;
    private readonly IBudgetMaintenanceService maintenanceService;
    private readonly IUserMessageBox messageBox;
    private readonly IUserQuestionBoxYesNo questionBox;
    private Guid dialogCorrelationId;
    private ExpenseSortMode expenseSortMode = ExpenseSortMode.Amount;
    private bool isLoadingBudgetModel;

    [SuppressMessage("Microsoft.Usage", "CA2214:DoNotCallOverridableMethodsInConstructors", Justification = "OnPropertyChange is ok to call here")]
    public TopBudgetController(
        IMessenger messenger,
        UserPrompts userPrompts,
        NewBudgetModelController newBudgetController,
        IBudgetMaintenanceService maintenanceService,
        IApplicationDatabaseFacade applicationDatabaseService)
        : base(messenger)
    {
        this.maintenanceService = maintenanceService ?? throw new ArgumentNullException(nameof(maintenanceService));
        this.applicationDatabaseService = applicationDatabaseService ?? throw new ArgumentNullException(nameof(applicationDatabaseService));
        this.questionBox = userPrompts.YesNoBox ?? throw new ArgumentNullException(nameof(userPrompts.YesNoBox));
        this.messageBox = userPrompts.MessageBox ?? throw new ArgumentNullException(nameof(userPrompts.MessageBox));
        this.inputBox = userPrompts.InputBox ?? throw new ArgumentNullException(nameof(userPrompts.InputBox));
        NewBudgetController = newBudgetController ?? throw new ArgumentNullException(nameof(newBudgetController));
        AddNewExpenseCommand = new RelayCommand<ExpenseBucket?>(OnAddNewExpenseExecute);
        AddNewIncomeCommand = new RelayCommand(OnAddNewIncomeExecute);
        DeleteBudgetItemCommand = new RelayCommand<object?>(OnDeleteBudgetItemCommandExecute);
        DetailsCommand = new RelayCommand(OnDetailsCommandExecute);
        EditBudgetNameCommand = new RelayCommand(OnEditBudgetName);
        NewBudgetCommand = new RelayCommand(OnAddNewBudgetCommandExecuted, () => CurrentBudget is not null);
        SortExpensesByAmountCommand = new RelayCommand(OnSortExpensesByAmountCommandExecuted);
        SortExpensesByCodeCommand = new RelayCommand(OnSortExpensesByCodeCommandExecuted);
        ToggleExpenseSortDirectionCommand = new RelayCommand(OnToggleExpenseSortDirectionCommandExecuted);
        ShowAllCommand = new RelayCommand(OnShowAllCommandExecuted);
        Shown = false;
        ExpenseView = new ListCollectionView(Expenses);

        Messenger.Register<TopBudgetController, NewBudgetModelReadyMessage>(this, OnAddNewBudgetReady);
        Messenger.Register<TopBudgetController, ShellDialogResponseMessage>(this, OnPopUpResponseReceived);
        this.maintenanceService.Closed += OnClosedNotificationReceived;
        this.maintenanceService.NewDataSourceAvailable += OnNewDataSourceAvailableNotificationReceived;
        this.maintenanceService.Saving += OnSavingNotificationReceived;
        this.maintenanceService.Validating += OnValidatingNotificationReceived;
        this.maintenanceService.Saved += OnSavedNotificationReceived;

        CurrentBudget = new BudgetCurrencyContext(this.maintenanceService.Budgets ?? new BudgetCollection(), this.maintenanceService.Budgets?.CurrentActiveBudget ?? new BudgetModel());
    }

    public IRelayCommand<ExpenseBucket?> AddNewExpenseCommand { get; }

    public IRelayCommand AddNewIncomeCommand { get; }

    [ObservableProperty]
    public partial string BudgetMenuItemName { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NoBudgetLoaded))]
    public partial BudgetCollection? Budgets { get; private set; }

    // ReSharper disable once MemberCanBePrivate.Global
    public BudgetCurrencyContext? CurrentBudget
    {
        get;

        private set
        {
            try
            {
                this.isLoadingBudgetModel = true;
                ReleaseListBindingEvents();
                field = value;
                if (field is null)
                {
                    Incomes = new BindingList<Income>();
                    Expenses = new BindingList<Expense>();
                }
                else
                {
                    SubscribeListBindingEvents();
                }

                ExpenseView = new ListCollectionView(Expenses);
                ApplyExpenseSort();
                OnPropertyChanged(nameof(Incomes));
                OnPropertyChanged(nameof(Expenses));
                OnPropertyChanged(nameof(ExpenseView));
                OnExpenseAmountPropertyChanged(null, EventArgs.Empty);
                OnIncomeAmountPropertyChanged(null, EventArgs.Empty);
                OnPropertyChanged();
                NewBudgetCommand.NotifyCanExecuteChanged();
            }
            finally
            {
                this.isLoadingBudgetModel = false;
            }
        }
    }

    public IRelayCommand<object?> DeleteBudgetItemCommand { get; }

    public IRelayCommand DetailsCommand { get; }

    // ReSharper disable once MemberCanBePrivate.Global
    [ObservableProperty]
    public partial bool Dirty { get; private set; }

    [UsedImplicitly]
    public IRelayCommand EditBudgetNameCommand { get; }

    public BindingList<Expense> Expenses { get; private set; } = new();

    public bool ExpenseSortAscending { get; private set; }

    public string ExpenseSortDirectionToolTip => ExpenseSortAscending ? "Sort expenses descending" : "Sort expenses ascending";

    // ReSharper disable once MemberCanBePrivate.Global
    [ObservableProperty]
    public partial decimal ExpenseTotal { get; private set; }

    public ICollectionView ExpenseView { get; private set; }

    public BindingList<Income> Incomes { get; private set; } = new();

    // ReSharper disable once MemberCanBePrivate.Global
    [ObservableProperty]
    public partial decimal IncomeTotal { get; private set; }

    public bool IsExpenseSortByAmount => this.expenseSortMode == ExpenseSortMode.Amount;

    public bool IsExpenseSortByCode => this.expenseSortMode == ExpenseSortMode.Code;

    public IRelayCommand NewBudgetCommand { get; }

    // ReSharper disable once MemberCanBePrivate.Global
    public NewBudgetModelController NewBudgetController { get; }

    public bool NoBudgetLoaded => Budgets is null;

    public IRelayCommand ShowAllCommand { get; }

    public IRelayCommand SortExpensesByAmountCommand { get; }

    public IRelayCommand SortExpensesByCodeCommand { get; }

    // ReSharper disable once MemberCanBePrivate.Global
    [ObservableProperty]
    public partial decimal Surplus { get; private set; }

    public IRelayCommand ToggleExpenseSortDirectionCommand { get; }

    // ReSharper disable once MemberCanBePrivate.Global
    public string? TruncatedFileName => Budgets?.StorageKey.TruncateLeft(100, true);

    [ObservableProperty]
    public partial bool Shown { get; set; }

    private void ApplyExpenseSort()
    {
        ExpenseView.SortDescriptions.Clear();
        ExpenseView.SortDescriptions.Add(new SortDescription(
            this.expenseSortMode == ExpenseSortMode.Amount
                ? nameof(Expense.Amount)
                : $"{nameof(Expense.Bucket)}.{nameof(BudgetBucket.Code)}",
            ExpenseSortAscending ? ListSortDirection.Ascending : ListSortDirection.Descending));
        ExpenseView.Refresh();
    }

    private void BudgetModelOnPropertyChanged(object? sender, PropertyChangedEventArgs propertyChangedEventArgs)
    {
        if (this.isLoadingBudgetModel)
        {
            return;
        }

        Dirty = true;
    }

    private void OnAddNewBudgetCommandExecuted()
    {
        if (CurrentBudget is null)
        {
            return;
        }

        var proposedDate = CurrentBudget.Model.EffectiveFrom.AddMonths(1);

        if (proposedDate < DateOnlyExt.Today())
        {
            var differenceInMonths = proposedDate.DurationInMonths(DateOnlyExt.Today());
            proposedDate = proposedDate.AddMonths(differenceInMonths);
        }

        NewBudgetController.ShowDialog(proposedDate);
    }

    private void OnAddNewBudgetReady(TopBudgetController recipient, NewBudgetModelReadyMessage message)
    {
        if (CurrentBudget is null)
        {
            return;
        }

        try
        {
            var budget = this.maintenanceService.CloneBudgetModel(CurrentBudget.Model, message.EffectiveFrom, message.BudgetCycle);
            ShowOtherBudget(budget);
        }
        catch (ArgumentException ex)
        {
            this.messageBox.Show(ex.Message, "Unable to create new budget");
        }
        catch (ValidationWarningException ex)
        {
            this.messageBox.Show(ex.Message, "Unable to create new budget");
        }
    }

    private void OnAddNewExpenseExecute(ExpenseBucket? expense)
    {
        Dirty = true;
        var newExpense = Expenses.AddNew();
        Debug.Assert(newExpense is not null);
        newExpense.Amount = 0;

        // New buckets must be created because the one passed in, is a single command parameter instance to be used as a type indicator only.
        // If it was used, the same instance would overwrite each time an expense is created.
        if (expense is SpentPerPeriodExpenseBucket)
        {
            newExpense.Bucket = new SpentPerPeriodExpenseBucket(string.Empty, string.Empty);
        }
        else
        {
            newExpense.Bucket = expense is SavedUpForExpenseBucket
                ? (BudgetBucket)new SavedUpForExpenseBucket(string.Empty, string.Empty)
                : throw new InvalidCastException("Invalid type passed to Add New Expense: " + expense);
        }

        Expenses.RaiseListChangedEvents = true;
        newExpense.PropertyChanged += OnExpenseAmountPropertyChanged;
        newExpense.Bucket.PropertyChanged += OnExpenseAmountPropertyChanged;
    }

    private void OnAddNewIncomeExecute()
    {
        Dirty = true;
        var newIncome = new Income { Bucket = new IncomeBudgetBucket(string.Empty, string.Empty), Amount = 0 };
        Incomes.Add(newIncome);
        newIncome.PropertyChanged += OnIncomeAmountPropertyChanged;
    }

    private void OnClosedNotificationReceived(object? sender, EventArgs eventArgs)
    {
        if (this.maintenanceService.Budgets is null)
        {
            CurrentBudget = null;
            Budgets = null;
        }
        else
        {
            CurrentBudget = new BudgetCurrencyContext(
                this.maintenanceService.Budgets,
                this.maintenanceService.Budgets.CurrentActiveBudget ?? this.maintenanceService.Budgets.ForDate(DateOnlyExt.Today()) ?? this.maintenanceService.Budgets.Last());
            Budgets = CurrentBudget.BudgetCollection;
            BudgetBucketBindingSource.BucketRepository = this.maintenanceService.BudgetBucketRepository;
            Messenger.Send(new BudgetReadyMessage(CurrentBudget, Budgets));
        }

        OnPropertyChanged(nameof(TruncatedFileName));
    }

    private void OnDeleteBudgetItemCommandExecute(object? budgetItem)
    {
        var response = this.questionBox.Show(
            "Are you sure you want to delete this budget bucket?\nAnalysis may not work correctly if transactions are allocated to this bucket.",
            "Delete Budget Bucket");
        if (response is null or false)
        {
            return;
        }

        Dirty = true;
        if (budgetItem is Expense expenseItem)
        {
            expenseItem.PropertyChanged -= OnExpenseAmountPropertyChanged;
            expenseItem.Bucket?.PropertyChanged -= OnExpenseAmountPropertyChanged;

            Expenses.Remove(expenseItem);
            return;
        }

        if (budgetItem is Income incomeItem)
        {
            incomeItem.PropertyChanged -= OnIncomeAmountPropertyChanged;
            incomeItem.Bucket?.PropertyChanged -= OnIncomeAmountPropertyChanged;

            Incomes.Remove(incomeItem);
        }
    }

    private void OnDetailsCommandExecute()
    {
        if (CurrentBudget is null)
        {
            return;
        }

        var popUpRequest = new ShellDialogRequestMessage(BudgetAnalyserFeature.Budget, CurrentBudget, ShellDialogType.Ok);
        Messenger.Send(popUpRequest);
    }

    partial void OnDirtyChanged(bool value)
    {
        if (value && CurrentBudget is not null)
        {
            CurrentBudget.Model.LastModified = DateTime.Now;
            this.applicationDatabaseService.NotifyOfChange(ApplicationDataType.Budget);
        }
    }

    private void OnEditBudgetName()
    {
        if (CurrentBudget is null)
        {
            return;
        }

        var result = this.inputBox.Show("Edit Budget Name", "Enter a new name", CurrentBudget.Model.Name);
        if (string.IsNullOrWhiteSpace(result))
        {
            return;
        }

        // Dirty is set by BudgetModelOnPropertyChanged.
        CurrentBudget.Model.Name = result;
    }

    private void OnExpenseAmountPropertyChanged(object? sender, EventArgs propertyChangedEventArgs)
    {
        if (!this.isLoadingBudgetModel && ExpenseTotal != 0)
        {
            Dirty = true;
        }

        ExpenseTotal = Expenses.Sum(x => x.Amount);
        Surplus = IncomeTotal - ExpenseTotal;
        ExpenseView.Refresh();
    }

    private void OnIncomeAmountPropertyChanged(object? sender, EventArgs propertyChangedEventArgs)
    {
        if (!this.isLoadingBudgetModel && IncomeTotal != 0)
        {
            Dirty = true;
        }

        IncomeTotal = Incomes.Sum(x => x.Amount);
        Surplus = IncomeTotal - ExpenseTotal;
    }

    private void OnNewDataSourceAvailableNotificationReceived(object? sender, EventArgs eventArgs)
    {
        SyncDataFromBudgetService();
    }

    private void OnPopUpResponseReceived(TopBudgetController recipient, ShellDialogResponseMessage message)
    {
        if (!message.IsItForMe(this.dialogCorrelationId))
        {
            return;
        }

        var viewModel = (BudgetSelectionViewModel)message.Content;
        if (CurrentBudget is null || viewModel.Selected == CurrentBudget.Model || viewModel.Selected is null)
        {
            return;
        }

        ShowOtherBudget(viewModel.Selected);
    }

    private void OnSavedNotificationReceived(object? sender, EventArgs eventArgs)
    {
        OnPropertyChanged(nameof(TruncatedFileName));
        Dirty = false;
    }

    private void OnSavingNotificationReceived(object? sender, ValidatingEventArgs args)
    {
        SyncDataToBudgetService();
    }

    private void OnShowAllCommandExecuted()
    {
        SelectOtherBudget();
    }

    partial void OnShownChanged(bool value)
    {
        BudgetMenuItemName = value ? CloseBudgetMenuName : EditBudgetMenuName;
    }

    private void OnSortExpensesByAmountCommandExecuted()
    {
        SetExpenseSortMode(ExpenseSortMode.Amount);
    }

    private void OnSortExpensesByCodeCommandExecuted()
    {
        SetExpenseSortMode(ExpenseSortMode.Code);
    }

    private void OnToggleExpenseSortDirectionCommandExecuted()
    {
        ExpenseSortAscending = !ExpenseSortAscending;
        OnPropertyChanged(nameof(ExpenseSortAscending));
        OnPropertyChanged(nameof(ExpenseSortDirectionToolTip));
        ApplyExpenseSort();
    }

    private void OnValidatingNotificationReceived(object? sender, ValidatingEventArgs eventArgs)
    {
        if (Dirty)
        {
            SyncDataToBudgetService();
        }
    }

    private void ReleaseListBindingEvents()
    {
        if (CurrentBudget is null)
        {
            return;
        }

        CurrentBudget.Model.PropertyChanged -= BudgetModelOnPropertyChanged;
        foreach (var item in Incomes)
        {
            item.PropertyChanged -= OnIncomeAmountPropertyChanged;
            item.Bucket?.PropertyChanged -= OnIncomeAmountPropertyChanged;
        }

        foreach (var item in Expenses)
        {
            item.PropertyChanged -= OnExpenseAmountPropertyChanged;
            item.Bucket?.PropertyChanged -= OnExpenseAmountPropertyChanged;
        }
    }

    private void SelectOtherBudget()
    {
        if (Budgets is null)
        {
            return;
        }

        this.dialogCorrelationId = Guid.NewGuid();
        var popUpRequest = new ShellDialogRequestMessage(BudgetAnalyserFeature.Budget, new BudgetSelectionViewModel(Budgets), ShellDialogType.Ok) { CorrelationId = this.dialogCorrelationId };
        Messenger.Send(popUpRequest);
    }

    private void SetExpenseSortMode(ExpenseSortMode sortMode)
    {
        if (this.expenseSortMode == sortMode)
        {
            return;
        }

        this.expenseSortMode = sortMode;
        OnPropertyChanged(nameof(IsExpenseSortByAmount));
        OnPropertyChanged(nameof(IsExpenseSortByCode));
        ApplyExpenseSort();
    }

    private void ShowOtherBudget(BudgetModel budgetToShow)
    {
        if (Budgets is null)
        {
            return;
        }

        CurrentBudget = new BudgetCurrencyContext(Budgets, budgetToShow);
        Shown = true;
        Dirty = false; // Need to reset this because events fire needlessly (in this case) as a result of setting the CurrentBudget.
    }

    private void SubscribeListBindingEvents()
    {
        if (CurrentBudget is null)
        {
            return;
        }

        CurrentBudget.Model.PropertyChanged += BudgetModelOnPropertyChanged;
        Incomes = new BindingList<Income>(CurrentBudget.Model.Incomes.ToList());
        Incomes.ToList().ForEach(i =>
        {
            i.PropertyChanged += OnIncomeAmountPropertyChanged;
            i.Bucket?.PropertyChanged += OnIncomeAmountPropertyChanged;
        });
        Expenses = new BindingList<Expense>(CurrentBudget.Model.Expenses.ToList());
        Expenses.ToList().ForEach(e =>
        {
            e.PropertyChanged += OnExpenseAmountPropertyChanged;
            e.Bucket?.PropertyChanged += OnExpenseAmountPropertyChanged;
        });
    }

    private void SyncDataFromBudgetService()
    {
        Budgets = this.maintenanceService.Budgets;
        if (Budgets is null)
        {
            var budget = new BudgetModel();
            CurrentBudget = new BudgetCurrencyContext(new BudgetCollection(budget), budget);
        }
        else
        {
            CurrentBudget = new BudgetCurrencyContext(Budgets, Budgets.CurrentActiveBudget ?? Budgets.Last());
        }

        BudgetBucketBindingSource.BucketRepository = this.maintenanceService.BudgetBucketRepository;
        OnPropertyChanged(nameof(TruncatedFileName));
        if (CurrentBudget is not null)
        {
            Messenger.Send(new BudgetReadyMessage(CurrentBudget, Budgets));
        }
    }

    private void SyncDataToBudgetService()
    {
        if (CurrentBudget is null)
        {
            return;
        }

        this.maintenanceService.UpdateIncomesAndExpenses(CurrentBudget.Model, Incomes, Expenses);
    }

    private enum ExpenseSortMode
    {
        Amount,
        Code
    }
}
