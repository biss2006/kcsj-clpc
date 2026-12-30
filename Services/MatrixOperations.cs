using System;
using kcsj.I18n;

namespace kcsj.Services
{
    public class MatrixOperations
    {
        private const double SingularTolerance = 1e-12;
        private const double CholeskyPivotTolerance = 1e-14;

        private readonly double[,] values;

        public int RowCount { get; }
        public int ColumnCount { get; }

        public double this[int row, int column]
        {
            get => values[row, column];
            set => values[row, column] = value;
        }

        // 初始化矩阵大小
        public MatrixOperations(int rowCount, int columnCount)
        {
            if (rowCount <= 0 || columnCount <= 0)
            {
                throw new ArgumentException(Localization.Get("Error_MatrixDimensionsPositive"));
            }

            RowCount = rowCount;
            ColumnCount = columnCount;
            values = new double[rowCount, columnCount];
        }

        // 从二维数组初始化矩阵
        public MatrixOperations(double[,] source)
        {
            ArgumentNullException.ThrowIfNull(source);

            RowCount = source.GetLength(0);
            ColumnCount = source.GetLength(1);

            if (RowCount <= 0 || ColumnCount <= 0)
            {
                throw new ArgumentException(Localization.Get("Error_MatrixDimensionsPositive"));
            }

            values = new double[RowCount, ColumnCount];

            for (int i = 0; i < RowCount; i++)
            {
                for (int j = 0; j < ColumnCount; j++)
                {
                    values[i, j] = source[i, j];
                }
            }
        }

        public MatrixOperations Add(MatrixOperations other)
        {
            if (RowCount != other.RowCount || ColumnCount != other.ColumnCount)
            {
                throw new ArgumentException(Localization.Get("Error_MatrixDimensionMismatchAdd"));
            }

            MatrixOperations result = new MatrixOperations(RowCount, ColumnCount);
            for (int i = 0; i < RowCount; i++)
            {
                for (int j = 0; j < ColumnCount; j++)
                {
                    result[i, j] = this[i, j] + other[i, j];
                }
            }
            return result;
        }

        public MatrixOperations Sub(MatrixOperations other)
        {
            if (RowCount != other.RowCount || ColumnCount != other.ColumnCount)
            {
                throw new ArgumentException(Localization.Get("Error_MatrixDimensionMismatchSub"));
            }

            MatrixOperations result = new MatrixOperations(RowCount, ColumnCount);
            for (int i = 0; i < RowCount; i++)
            {
                for (int j = 0; j < ColumnCount; j++)
                {
                    result[i, j] = this[i, j] - other[i, j];
                }
            }
            return result;
        }

        public MatrixOperations Multiply(MatrixOperations other)
        {
            if (ColumnCount != other.RowCount)
            {
                throw new ArgumentException(Localization.Get("Error_MatrixDimensionMismatchMultiply"));
            }

            MatrixOperations result = new MatrixOperations(RowCount, other.ColumnCount);
            for (int i = 0; i < RowCount; i++)
            {
                for (int j = 0; j < other.ColumnCount; j++)
                {
                    double sum = 0;
                    for (int k = 0; k < ColumnCount; k++)
                    {
                        sum += this[i, k] * other[k, j];
                    }
                    result[i, j] = sum;
                }
            }
            return result;
        }

        public MatrixOperations Transpose()
        {
            MatrixOperations result = new MatrixOperations(ColumnCount, RowCount);
            for (int i = 0; i < RowCount; i++)
            {
                for (int j = 0; j < ColumnCount; j++)
                {
                    result[j, i] = this[i, j];
                }
            }
            return result;
        }

        public double InfinityNorm()
        {
            double maxRowSum = 0;

            for (int i = 0; i < RowCount; i++)
            {
                double rowSum = 0;
                for (int j = 0; j < ColumnCount; j++)
                {
                    if (!double.IsFinite(values[i, j]))
                    {
                        throw new InvalidOperationException(Localization.Get("Error_MatrixNonFinite"));
                    }

                    rowSum += Math.Abs(values[i, j]);
                }

                maxRowSum = Math.Max(maxRowSum, rowSum);
            }

            return maxRowSum;
        }

        public MatrixOperations Inverse()
        {
            if (RowCount != ColumnCount)
            {
                throw new ArgumentException(Localization.Get("Error_MatrixSquareInverseOnly"));
            }

            int n = RowCount;
            double[,] augmented = new double[n, 2 * n];
            double[] rowScales = new double[n];
            double maxAbs = 0;

            for (int i = 0; i < n; i++)
            {
                double rowScale = 0;
                for (int j = 0; j < n; j++)
                {
                    double value = values[i, j];
                    if (!double.IsFinite(value))
                    {
                        throw new InvalidOperationException(Localization.Get("Error_MatrixNonFiniteInverse"));
                    }

                    augmented[i, j] = value;
                    rowScale = Math.Max(rowScale, Math.Abs(value));
                    maxAbs = Math.Max(maxAbs, Math.Abs(value));
                }

                rowScales[i] = rowScale;
                augmented[i, n + i] = 1;
            }

            if (maxAbs == 0)
            {
                throw new InvalidOperationException(Localization.Get("Error_MatrixSingular"));
            }

            double tolerance = SingularTolerance * maxAbs;

            // 带行尺度化的列主元高斯-若尔当消元
            for (int i = 0; i < n; i++)
            {
                int pivotRow = -1;
                double bestRatio = 0;

                for (int row = i; row < n; row++)
                {
                    if (rowScales[row] == 0)
                    {
                        continue;
                    }

                    double ratio = Math.Abs(augmented[row, i]) / rowScales[row];
                    if (ratio > bestRatio)
                    {
                        bestRatio = ratio;
                        pivotRow = row;
                    }
                }

                if (pivotRow < 0 || Math.Abs(augmented[pivotRow, i]) <= tolerance)
                {
                    throw new InvalidOperationException(Localization.Get("Error_MatrixSingularOrNearSingular"));
                }

                if (pivotRow != i)
                {
                    for (int col = 0; col < 2 * n; col++)
                    {
                        (augmented[i, col], augmented[pivotRow, col]) =
                            (augmented[pivotRow, col], augmented[i, col]);
                    }

                    (rowScales[i], rowScales[pivotRow]) = (rowScales[pivotRow], rowScales[i]);
                }

                double pivotValue = augmented[i, i];
                for (int col = 0; col < 2 * n; col++)
                {
                    augmented[i, col] /= pivotValue;
                }

                for (int row = 0; row < n; row++)
                {
                    if (row == i)
                    {
                        continue;
                    }

                    double factor = augmented[row, i];
                    if (factor == 0)
                    {
                        continue;
                    }

                    augmented[row, i] = 0;
                    for (int col = i + 1; col < 2 * n; col++)
                    {
                        augmented[row, col] -= factor * augmented[i, col];
                    }
                }
            }

            MatrixOperations inverse = new MatrixOperations(n, n);
            for (int i = 0; i < n; i++)
            {
                for (int j = 0; j < n; j++)
                {
                    inverse[i, j] = augmented[i, n + j];
                }
            }
            return inverse;
        }

        /// <summary>
        /// 使用列尺度化 Cholesky 分解求解对称正定方程 A x = rhs。
        /// </summary>
        public MatrixOperations SolveSymmetricPositiveDefinite(MatrixOperations rhs)
        {
            if (rhs.RowCount != RowCount)
            {
                throw new ArgumentException(Localization.Get("Error_MatrixRowMismatchSolve"));
            }

            (double[][] lower, double[] scales) = FactorSymmetricPositiveDefinite();
            int n = RowCount;
            int columnCount = rhs.ColumnCount;
            MatrixOperations result = new MatrixOperations(n, columnCount);
            double[] y = new double[n];
            double[] x = new double[n];

            for (int column = 0; column < columnCount; column++)
            {
                for (int i = 0; i < n; i++)
                {
                    double value = rhs[i, column] / scales[i];
                    double[] lowerRow = lower[i];
                    for (int k = 0; k < i; k++)
                    {
                        value -= lowerRow[k] * y[k];
                    }

                    y[i] = value / lowerRow[i];
                }

                for (int i = n - 1; i >= 0; i--)
                {
                    double value = y[i];
                    for (int k = i + 1; k < n; k++)
                    {
                        value -= lower[k][i] * x[k];
                    }

                    x[i] = value / lower[i][i];
                }

                for (int i = 0; i < n; i++)
                {
                    result[i, column] = x[i] / scales[i];
                }
            }

            return result;
        }

        /// <summary>
        /// 使用列尺度化 Cholesky 分解求对称正定矩阵的逆。
        /// </summary>
        public MatrixOperations InverseSymmetricPositiveDefinite()
        {
            (double[][] lower, double[] scales) = FactorSymmetricPositiveDefinite();
            int n = RowCount;

            // 计算下三角矩阵 L 的逆（仅保存下三角部分）
            double[][] lowerInverse = new double[n][];
            for (int i = 0; i < n; i++)
            {
                lowerInverse[i] = new double[i + 1];
                double[] lowerRow = lower[i];
                double[] inverseRow = lowerInverse[i];
                inverseRow[i] = 1.0 / lowerRow[i];

                for (int j = 0; j < i; j++)
                {
                    double sum = 0;
                    for (int k = j; k < i; k++)
                    {
                        sum += lowerRow[k] * lowerInverse[k][j];
                    }

                    inverseRow[j] = -sum / lowerRow[i];
                }
            }

            // B^-1 = (L L^T)^-1 = L^-T L^-1，再还原列尺度；利用对称性只计算下三角
            MatrixOperations inverse = new MatrixOperations(n, n);
            for (int i = 0; i < n; i++)
            {
                for (int j = 0; j <= i; j++)
                {
                    double sum = 0;
                    for (int k = i; k < n; k++)
                    {
                        sum += lowerInverse[k][i] * lowerInverse[k][j];
                    }

                    double value = sum / (scales[i] * scales[j]);
                    inverse[i, j] = value;
                    inverse[j, i] = value;
                }
            }

            return inverse;
        }

        private (double[][] Lower, double[] Scales) FactorSymmetricPositiveDefinite()
        {
            if (RowCount != ColumnCount)
            {
                throw new ArgumentException(Localization.Get("Error_MatrixSquareCholeskyOnly"));
            }

            int n = RowCount;
            double[] scales = new double[n];

            for (int i = 0; i < n; i++)
            {
                double diagonal = values[i, i];
                if (!double.IsFinite(diagonal))
                {
                    throw new InvalidOperationException(Localization.Get("Error_MatrixNonFinite"));
                }

                if (diagonal <= 0)
                {
                    throw new InvalidOperationException(Localization.Get("Error_MatrixNotPositiveDefinite"));
                }

                scales[i] = Math.Sqrt(diagonal);
            }

            // 仅保存和使用下三角部分，减少一半对称元素的存储与计算
            double[][] scaled = new double[n][];
            for (int i = 0; i < n; i++)
            {
                scaled[i] = new double[i + 1];
                for (int j = 0; j <= i; j++)
                {
                    double value = values[i, j];
                    double transposeValue = values[j, i];

                    if (!double.IsFinite(value) || !double.IsFinite(transposeValue))
                    {
                        throw new InvalidOperationException(Localization.Get("Error_MatrixNonFinite"));
                    }

                    double tolerance = SingularTolerance * Math.Max(
                        1.0,
                        Math.Max(Math.Abs(value), Math.Abs(transposeValue)));
                    if (Math.Abs(value - transposeValue) > tolerance)
                    {
                        throw new InvalidOperationException(Localization.Get("Error_MatrixAsymmetric"));
                    }

                    scaled[i][j] = 0.5 * (value + transposeValue) / (scales[i] * scales[j]);
                }
            }

            double[][] lower = new double[n][];

            for (int i = 0; i < n; i++)
            {
                lower[i] = new double[i + 1];
                double[] scaledRow = scaled[i];
                double[] lowerRow = lower[i];

                for (int j = 0; j <= i; j++)
                {
                    double sum = scaledRow[j];
                    double[] lowerJ = lower[j];
                    for (int k = 0; k < j; k++)
                    {
                        sum -= lowerRow[k] * lowerJ[k];
                    }

                    if (i == j)
                    {
                        if (!double.IsFinite(sum) || sum <= CholeskyPivotTolerance)
                        {
                            throw new InvalidOperationException(
                                Localization.Get("Error_MatrixSingularCholesky"));
                        }

                        lowerRow[i] = Math.Sqrt(sum);
                    }
                    else
                    {
                        lowerRow[j] = sum / lowerJ[j];
                    }
                }
            }

            return (lower, scales);
        }
    }
}
