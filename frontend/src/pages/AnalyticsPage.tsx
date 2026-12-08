import { useState } from 'react'
import { keepPreviousData, useQuery } from '@tanstack/react-query'
import { ApiError, api, errorMessage } from '../api'
import type { AnalyticsDay } from '../api'
import { useAuth } from '../auth-context'
import { EmptyState, ErrorNote, Loading } from '../components/Ui'

const RANGES = [
  { days: 7, label: '7 天' },
  { days: 30, label: '30 天' },
] as const

/** 图表按百分比布局：08%–84% 是绘图区，柱子和网格线都换算成百分比。 */
const PLOT_TOP = 8
const PLOT_BASE = 84
const PLOT_HEIGHT = PLOT_BASE - PLOT_TOP

const PATH_LABELS: { pattern: string; label: string }[] = [
  { pattern: '/banks/:id/settings', label: '题库设置' },
  { pattern: '/banks/:id/questions', label: '题目设置' },
  { pattern: '/banks/:id/pools', label: '选项池' },
  { pattern: '/banks/:id/import', label: '批量导入' },
  { pattern: '/banks/:id', label: '题库详情' },
  { pattern: '/banks', label: '题库' },
  { pattern: '/practice/:id', label: '练习' },
  { pattern: '/notes/import', label: '讲义导入' },
  { pattern: '/notes/:id', label: '讲义阅读' },
  { pattern: '/notes', label: '讲义' },
  { pattern: '/resources/:id', label: '资源详情' },
  { pattern: '/resources', label: '资源' },
  { pattern: '/public', label: '公开' },
  { pattern: '/favorites', label: '收藏' },
  { pattern: '/leaderboard', label: '排行' },
  { pattern: '/analytics', label: '分析' },
  { pattern: '/settings', label: '设置' },
  { pattern: '/s/:code', label: '分享链接' },
  { pattern: '/', label: '最近' },
]

const PATH_MATCHERS = PATH_LABELS.map(({ pattern, label }) => ({
  label,
  parts: pattern.split('/').filter(Boolean),
}))

const COUNT_FORMAT = new Intl.NumberFormat('zh-CN')

function formatCount(value: number): string {
  return COUNT_FORMAT.format(value)
}

function shortDate(date: string): string {
  const head = date.slice(0, 10)
  return head.length === 10 && head[4] === '-' ? head.slice(5) : date
}

function friendlyPath(path: string): string {
  const cleaned = path.split(/[?#]/)[0].replace(/\/+$/, '')
  const segments = cleaned.split('/').filter(Boolean)
  for (const matcher of PATH_MATCHERS) {
    if (matcher.parts.length !== segments.length) continue
    const matched = matcher.parts.every(
      (part, index) => part.startsWith(':') || part === segments[index],
    )
    if (matched) return matcher.label
  }
  return path
}

/** 天数少时标首、中、尾；天数多时大约每七天一个，再补上最后一天。 */
function tickIndices(count: number): number[] {
  if (count <= 0) return []
  if (count <= 10) return [...new Set([0, Math.floor((count - 1) / 2), count - 1])]
  const step = Math.ceil(count / 7)
  const indices: number[] = []
  for (let index = 0; index < count; index += step) indices.push(index)
  if (indices[indices.length - 1] !== count - 1) indices.push(count - 1)
  return indices
}

/** 纵轴上限取一个整齐的数，并给峰值上方留出标字的空间。 */
function axisTop(peak: number): number {
  if (peak < 5) return peak + 1
  const exponent = 10 ** Math.floor(Math.log10(peak))
  for (const scale of [exponent, exponent * 10]) {
    for (const step of [1, 1.2, 1.5, 2, 2.5, 3, 4, 5, 6, 8, 10]) {
      const candidate = step * scale
      if (candidate >= peak * 1.12) return candidate
    }
  }
  return peak * 1.2
}

function TrendChart({ trend }: { trend: AnalyticsDay[] }) {
  const count = trend.length
  const max = trend.reduce((value, day) => Math.max(value, day.views), 0)
  const top = axisTop(max)

  let peakIndex = 0
  for (let index = 1; index < count; index += 1) {
    if (trend[index].views > trend[peakIndex].views) peakIndex = index
  }

  const slot = 100 / count
  const barWidth = slot * 0.62
  const peakX = (peakIndex + 0.5) * slot
  const peakY = PLOT_BASE - (trend[peakIndex].views / top) * PLOT_HEIGHT
  const peakAnchor = peakX < 14 ? 'start' : peakX > 86 ? 'end' : 'middle'
  const showPeak = peakY >= PLOT_TOP + 5
  const ticks = tickIndices(count)

  return (
    <div className="analytics-chart">
      <div className="analytics-chart-y" aria-hidden="true">
        <span className="analytics-y-tick" data-pos="top">
          {formatCount(top)}
        </span>
        <span className="analytics-y-tick" data-pos="mid">
          {formatCount(Math.floor(top / 2))}
        </span>
        <span className="analytics-y-tick" data-pos="base">
          0
        </span>
      </div>

      <svg className="analytics-chart-svg" aria-hidden="true" focusable="false">
        {[0, 0.5, 1].map((ratio) => {
          const y = PLOT_TOP + ratio * PLOT_HEIGHT
          return (
            <line
              key={ratio}
              className={
                ratio === 1 ? 'analytics-grid-line analytics-axis-line' : 'analytics-grid-line'
              }
              x1="0"
              x2="100%"
              y1={`${y}%`}
              y2={`${y}%`}
            />
          )
        })}

        {trend.map((day, index) => {
          if (day.views <= 0) return null
          const height = Math.max(1.2, (day.views / top) * PLOT_HEIGHT)
          const x = index * slot + (slot - barWidth) / 2
          return (
            <rect
              key={day.date}
              className="analytics-bar"
              x={`${x}%`}
              y={`${PLOT_BASE - height}%`}
              width={`${barWidth}%`}
              height={`${height}%`}
            >
              <title>{`${shortDate(day.date)} · ${day.views} 次访问`}</title>
            </rect>
          )
        })}

        {showPeak ? (
          <text
            className="analytics-peak-label"
            x={`${peakX}%`}
            y={`${peakY - 2}%`}
            textAnchor={peakAnchor}
          >
            {`${formatCount(trend[peakIndex].views)} 次`}
          </text>
        ) : null}

        {ticks.map((index) => {
          const isLast = index === count - 1
          return (
            <text
              key={trend[index].date}
              className={
                index === 0 || isLast
                  ? 'analytics-tick'
                  : 'analytics-tick analytics-tick-secondary'
              }
              x={`${(index + 0.5) * slot}%`}
              y={`${PLOT_BASE + 8}%`}
              textAnchor={index === 0 ? 'start' : isLast ? 'end' : 'middle'}
            >
              {shortDate(trend[index].date)}
            </text>
          )
        })}
      </svg>
    </div>
  )
}

export function AnalyticsPage() {
  const { user, isLoading: authLoading } = useAuth()
  const isAdmin = user?.isAdmin === true
  const [days, setDays] = useState<number>(7)

  const summaryQuery = useQuery({
    queryKey: ['analytics', days],
    queryFn: () => api.analyticsSummary(days),
    enabled: isAdmin,
    placeholderData: keepPreviousData,
    staleTime: 60_000,
  })

  const summary = summaryQuery.data
  const trend = summary?.trend ?? []
  const topPaths = summary?.topPaths ?? []
  const hasTrend = trend.some((day) => day.views > 0)
  const maxPathViews = topPaths.reduce((value, item) => Math.max(value, item.views), 0)
  const dailyAverage = summary && summary.days > 0 ? Math.round(summary.views / summary.days) : 0

  const loadError = summaryQuery.error
  const loadErrorMessage =
    loadError instanceof ApiError && loadError.status === 403
      ? '只有管理员能看访问分析'
      : errorMessage(loadError)

  return (
    <div>
      <header className="page-header">
        <div className="page-heading">
          <p className="eyebrow">班级</p>
          <h1>访问分析</h1>
          <p className="page-sub">按页面浏览统计，只保留最近 180 天。</p>
        </div>
        {isAdmin ? (
          <div className="header-actions analytics-range">
            <div className="segmented" role="group" aria-label="统计范围">
              {RANGES.map((option) => (
                <button
                  key={option.days}
                  type="button"
                  className={days === option.days ? 'segment active' : 'segment'}
                  aria-pressed={days === option.days}
                  onClick={() => setDays(option.days)}
                >
                  {option.label}
                </button>
              ))}
            </div>
          </div>
        ) : null}
      </header>

      {authLoading ? <Loading /> : null}

      {!authLoading && !isAdmin ? (
        <EmptyState title="只有班级管理员能看访问分析" hint="需要查看数据时，请联系班级管理员。" />
      ) : null}

      {!authLoading && isAdmin ? (
        <>
          {summaryQuery.isPending ? <Loading /> : null}
          {summaryQuery.isError ? <ErrorNote message={loadErrorMessage} /> : null}

          {summary ? (
            <div className="analytics-stack">
              <div className="analytics-metrics">
                <div className="card analytics-metric">
                  <p className="analytics-metric-label">总访问量</p>
                  <p className="analytics-metric-value">{formatCount(summary.views)}</p>
                  <p className="analytics-metric-hint muted">按页面浏览计次</p>
                </div>
                <div className="card analytics-metric">
                  <p className="analytics-metric-label">独立访客</p>
                  <p className="analytics-metric-value">{formatCount(summary.visitors)}</p>
                  <p className="analytics-metric-hint muted">窗口内去重</p>
                </div>
                <div className="card analytics-metric">
                  <p className="analytics-metric-label">日均访问</p>
                  <p className="analytics-metric-value">{formatCount(dailyAverage)}</p>
                  <p className="analytics-metric-hint muted">
                    {summary.days > 0 ? `${summary.days} 天平均` : '窗口内平均'}
                  </p>
                </div>
              </div>

              <section className="card card-pad analytics-section" aria-labelledby="analytics-trend">
                <div className="section-head">
                  <h2 className="section-title" id="analytics-trend">
                    每日访问量
                  </h2>
                  <p className="muted">最近 {summary.days} 天</p>
                </div>

                {hasTrend ? (
                  <>
                    <TrendChart trend={trend} />
                    <table className="sr-only">
                      <caption>每日访问量与独立访客（最近 {summary.days} 天）</caption>
                      <thead>
                        <tr>
                          <th scope="col">日期</th>
                          <th scope="col">访问量</th>
                          <th scope="col">独立访客</th>
                        </tr>
                      </thead>
                      <tbody>
                        {trend.map((day) => (
                          <tr key={day.date}>
                            <th scope="row">{shortDate(day.date)}</th>
                            <td>{day.views}</td>
                            <td>{day.visitors}</td>
                          </tr>
                        ))}
                      </tbody>
                    </table>
                  </>
                ) : (
                  <p className="analytics-empty-note muted">这几天还没有访问记录</p>
                )}
              </section>

              <section className="card card-pad analytics-section" aria-labelledby="analytics-paths">
                <div className="section-head">
                  <h2 className="section-title" id="analytics-paths">
                    热门页面
                  </h2>
                  <p className="muted">按访问量排序</p>
                </div>

                {topPaths.length === 0 ? (
                  <p className="analytics-empty-note muted">这几天还没有页面记录</p>
                ) : (
                  <ul className="analytics-paths">
                    {topPaths.slice(0, 10).map((item, index) => {
                      const name = friendlyPath(item.path)
                      const width =
                        maxPathViews > 0 ? Math.max(3, (item.views / maxPathViews) * 100) : 0
                      return (
                        <li className="analytics-path" key={item.path}>
                          <div className="analytics-path-row">
                            <span className="analytics-path-rank">{index + 1}</span>
                            <span className="analytics-path-text">
                              <span className="analytics-path-name" title={item.path}>
                                {name}
                              </span>
                              {name !== item.path ? (
                                <code className="analytics-path-raw" title={item.path}>
                                  {item.path}
                                </code>
                              ) : null}
                            </span>
                            <span className="analytics-path-views">
                              {formatCount(item.views)}
                              <span className="analytics-path-unit"> 次</span>
                            </span>
                          </div>
                          <div className="analytics-path-track" aria-hidden="true">
                            <span className="analytics-path-bar" style={{ width: `${width}%` }} />
                          </div>
                        </li>
                      )
                    })}
                  </ul>
                )}
              </section>
            </div>
          ) : null}
        </>
      ) : null}
    </div>
  )
}
