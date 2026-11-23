using System.ComponentModel;
using System.Windows;

namespace BudgetAnalyser.Budget;

/// <summary>
///     Interaction logic for TopBudgetMaintenance.xaml
/// </summary>
public partial class TopBudgetMaintenance
{
    public TopBudgetMaintenance()
    {
        InitializeComponent();
    }

    private TopBudgetController Controller => (TopBudgetController)DataContext;

    private void OnDataContextChanged(object? sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.OldValue is TopBudgetController controller)
        {
            controller.Expenses.ListChanged -= OnExpensesListChanged;
            controller.Incomes.ListChanged -= OnIncomesListChanged;
        }

        Controller.Expenses.ListChanged += OnExpensesListChanged;
        Controller.Incomes.ListChanged += OnIncomesListChanged;
    }

    private void OnExpensesListChanged(object? sender, ListChangedEventArgs listChangedEventArgs)
    {
        if (listChangedEventArgs.ListChangedType == ListChangedType.ItemAdded)
        {
            var expense = Controller.Expenses[listChangedEventArgs.NewIndex];
            this.Expenses.SelectedItem = expense;
            this.Expenses.ScrollIntoView(expense);
        }
    }

    private void OnIncomesListChanged(object? sender, ListChangedEventArgs listChangedEventArgs)
    {
        if (listChangedEventArgs.ListChangedType == ListChangedType.ItemAdded)
        {
            this.IncomesListScrollViewer.ScrollToBottom();
            var count = this.Incomes.Items.Count == 0 ? 0 : this.Incomes.Items.Count - 1;
            this.Incomes.SelectedIndex = count;
        }
    }
}
