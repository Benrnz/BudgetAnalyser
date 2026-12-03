using System.Collections;
using BudgetAnalyser.Engine.Budget;

namespace BudgetAnalyser.Budget;

public partial class TopBudgetController
{
    private sealed class ExpenseComparer(ExpenseSortMode sortMode, bool ascending) : IComparer
    {
        public int Compare(object? x, object? y)
        {
            if (ReferenceEquals(x, y))
            {
                return 0;
            }

            if (x is not Expense expenseX)
            {
                return -1;
            }

            if (y is not Expense expenseY)
            {
                return 1;
            }

            var xIsActive = expenseX.Bucket?.Active == true;
            var yIsActive = expenseY.Bucket?.Active == true;
            if (xIsActive != yIsActive)
            {
                return xIsActive ? -1 : 1;
            }

            var comparison = sortMode == ExpenseSortMode.Amount
                ? expenseX.Amount.CompareTo(expenseY.Amount)
                : StringComparer.Ordinal.Compare(expenseX.Bucket?.Code, expenseY.Bucket?.Code);

            return ascending ? comparison : -comparison;
        }
    }
}
