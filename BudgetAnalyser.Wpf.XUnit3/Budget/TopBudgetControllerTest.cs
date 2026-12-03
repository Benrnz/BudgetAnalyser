using BudgetAnalyser.Budget;
using BudgetAnalyser.Engine.Budget;
using BudgetAnalyser.Engine.Services;
using CommunityToolkit.Mvvm.Messaging;
using NSubstitute;
using Rees.Wpf.Contracts;
using Shouldly;

namespace BudgetAnalyser.Wpf.XUnit3.Budget;

public class TopBudgetControllerTest
{
    [Fact]
    public void Constructor_ShouldSortExpensesByAmountDescending()
    {
        var subject = CreateSubject();
        AddExpense(subject, "SMALL", 10);
        AddExpense(subject, "LARGE", 30);

        subject.IsExpenseSortByAmount.ShouldBeTrue();
        subject.IsExpenseSortByCode.ShouldBeFalse();
        subject.ExpenseSortAscending.ShouldBeFalse();
        subject.ExpenseView.Cast<Expense>().Select(expense => expense.Bucket!.Code)
            .ShouldBe(["LARGE", "SMALL"]);
    }

    [Fact]
    public void SortCommands_ShouldChangeExpenseViewAndPreserveSourceOrder()
    {
        var subject = CreateSubject();
        var small = AddExpense(subject, "ZED", 10);
        var large = AddExpense(subject, "ALPHA", 30);
        var sourceOrder = subject.Expenses.ToArray();

        subject.SortExpensesByCodeCommand.Execute(null);

        subject.IsExpenseSortByAmount.ShouldBeFalse();
        subject.IsExpenseSortByCode.ShouldBeTrue();
        subject.ExpenseView.Cast<Expense>().Select(expense => expense.Bucket!.Code)
            .ShouldBe(["ZED", "ALPHA"]);

        small.Bucket!.Code = "BETA";
        subject.ExpenseView.Cast<Expense>().Select(expense => expense.Bucket!.Code)
            .ShouldBe(["BETA", "ALPHA"]);

        subject.ToggleExpenseSortDirectionCommand.Execute(null);

        subject.ExpenseSortAscending.ShouldBeTrue();
        subject.ExpenseView.Cast<Expense>().Select(expense => expense.Bucket!.Code)
            .ShouldBe(["ALPHA", "BETA"]);

        subject.SortExpensesByAmountCommand.Execute(null);

        subject.IsExpenseSortByAmount.ShouldBeTrue();
        subject.IsExpenseSortByCode.ShouldBeFalse();
        subject.ExpenseView.Cast<Expense>().Select(expense => expense.Amount)
            .ShouldBe([10, 30]);

        small.Amount = 40;
        subject.ExpenseView.Cast<Expense>().Select(expense => expense.Amount)
            .ShouldBe([30, 40]);

        subject.Expenses.Count.ShouldBe(sourceOrder.Length);
        for (var index = 0; index < sourceOrder.Length; index++)
        {
            subject.Expenses[index].ShouldBeSameAs(sourceOrder[index]);
        }

        large.Amount.ShouldBe(30);
    }

    [Fact]
    public void SortCommand_WhenExecutedForCurrentSortMode_ShouldKeepSelectionEnabled()
    {
        var subject = CreateSubject();
        var changedProperties = new List<string?>();
        subject.PropertyChanged += (_, args) => changedProperties.Add(args.PropertyName);

        subject.SortExpensesByAmountCommand.Execute(null);

        subject.IsExpenseSortByAmount.ShouldBeTrue();
        subject.IsExpenseSortByCode.ShouldBeFalse();
        changedProperties.ShouldContain(nameof(TopBudgetController.IsExpenseSortByAmount));
        changedProperties.ShouldContain(nameof(TopBudgetController.IsExpenseSortByCode));
    }

    [Fact]
    public void SortCommands_ShouldKeepInactiveExpensesAtTheBottom()
    {
        var subject = CreateSubject();
        var activeCodeB = AddExpense(subject, "B", 20);
        var activeCodeA = AddExpense(subject, "A", 40);
        var inactiveCodeZ = AddExpense(subject, "Z", 100);
        var inactiveCodeZero = AddExpense(subject, "0", 1);
        inactiveCodeZ.Bucket!.Active = false;
        inactiveCodeZero.Bucket!.Active = false;

        subject.ExpenseView.Cast<Expense>().Select(expense => expense.Bucket!.Code)
            .ShouldBe(["A", "B", "Z", "0"]);

        subject.SortExpensesByCodeCommand.Execute(null);
        subject.ExpenseView.Cast<Expense>().Select(expense => expense.Bucket!.Code)
            .ShouldBe(["B", "A", "Z", "0"]);

        subject.ToggleExpenseSortDirectionCommand.Execute(null);
        subject.ExpenseView.Cast<Expense>().Select(expense => expense.Bucket!.Code)
            .ShouldBe(["A", "B", "0", "Z"]);

        subject.SortExpensesByAmountCommand.Execute(null);
        subject.ExpenseView.Cast<Expense>().Select(expense => expense.Bucket!.Code)
            .ShouldBe(["B", "A", "0", "Z"]);

        activeCodeB.Bucket!.Active = false;
        activeCodeA.Bucket!.Active = false;
        subject.ExpenseView.Cast<Expense>().Select(expense => expense.Bucket!.Code)
            .ShouldBe(["0", "B", "A", "Z"]);
    }

    private static Expense AddExpense(TopBudgetController subject, string code, decimal amount)
    {
        subject.AddNewExpenseCommand.Execute(new SpentPerPeriodExpenseBucket());
        var expense = subject.Expenses[subject.Expenses.Count - 1];
        expense.Bucket!.Code = code;
        expense.Amount = amount;
        return expense;
    }

    private static TopBudgetController CreateSubject()
    {
        var messenger = new WeakReferenceMessenger();
        var prompts = new UserPrompts(
            Substitute.For<IUserMessageBox>(),
            () => Substitute.For<IUserPromptOpenFile>(),
            () => Substitute.For<IUserPromptSaveFile>(),
            Substitute.For<IUserQuestionBoxYesNo>(),
            Substitute.For<IUserInputBox>());
        var newBudgetController = new NewBudgetModelController(messenger, prompts);
        var maintenanceService = Substitute.For<IBudgetMaintenanceService>();
        maintenanceService.Budgets.Returns(new BudgetCollection(new BudgetModel()));
        return new TopBudgetController(
            messenger,
            prompts,
            newBudgetController,
            maintenanceService,
            Substitute.For<IApplicationDatabaseFacade>());
    }
}
