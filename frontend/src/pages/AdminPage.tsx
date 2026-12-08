import { useState } from 'react'
import { Link } from 'react-router-dom'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { ApiError, api, errorMessage } from '../api'
import type { AdminMember, AdminOverview, Bank, NoteSummary, ResourceItem } from '../api'
import { useAuth } from '../auth-context'
import { Avatar } from '../components/Avatar'
import { Icon } from '../components/Icon'
import { EmptyState, ErrorNote, Loading } from '../components/Ui'
import { formatDate } from '../format'

type AdminTab = 'banks' | 'notes' | 'resources' | 'members'

const TABS: { key: AdminTab; label: string }[] = [
  { key: 'banks', label: '题库' },
  { key: 'notes', label: '讲义' },
  { key: 'resources', label: '资源' },
  { key: 'members', label: '成员' },
]

const EMPTY_BANKS: Bank[] = []
const EMPTY_NOTES: NoteSummary[] = []
const EMPTY_RESOURCES: ResourceItem[] = []
const EMPTY_MEMBERS: AdminMember[] = []

const COUNT_FORMAT = new Intl.NumberFormat('zh-CN')

const RESOURCE_KIND_LABELS: Record<ResourceItem['previewKind'], string> = {
  pdf: 'PDF',
  image: '图片',
  other: '其他',
}

function formatCount(value: number): string {
  return COUNT_FORMAT.format(value)
}

function formatBytes(bytes: number): string {
  if (!Number.isFinite(bytes) || bytes <= 0) return '0 B'
  const units = ['B', 'KB', 'MB', 'GB', 'TB']
  const exponent = Math.min(
    units.length - 1,
    Math.max(0, Math.floor(Math.log(bytes) / Math.log(1024))),
  )
  const value = bytes / 1024 ** exponent
  const digits = exponent === 0 || value >= 10 ? 0 : 1
  return `${value.toFixed(digits)} ${units[exponent]}`
}

function dateLabel(value: string | null | undefined): string {
  return formatDate(value) || '—'
}

function ownerLabel(value: string | null | undefined): string {
  return value?.trim() || '未知'
}

function adminErrorMessage(error: unknown): string {
  if (error instanceof ApiError && error.status === 403) return '只有管理员能看'
  return errorMessage(error)
}

function matches(query: string, parts: (string | null | undefined)[]): boolean {
  if (!query) return true
  return parts.join('\n').toLowerCase().includes(query)
}

function VisibilityBadge({ value }: { value: string | null | undefined }) {
  const isPublic = value === 'public'
  return (
    <span className={isPublic ? 'badge' : 'badge badge-quiet'}>
      {isPublic ? '公开' : '私有'}
    </span>
  )
}

function AdminSearch({
  value,
  onChange,
  placeholder,
  label,
}: {
  value: string
  onChange: (value: string) => void
  placeholder: string
  label: string
}) {
  return (
    <div className="search-field admin-search">
      <Icon name="search" size={16} className="search-field-icon" />
      <input
        type="search"
        className="input search-input"
        placeholder={placeholder}
        aria-label={label}
        value={value}
        onChange={(event) => onChange(event.target.value)}
      />
      {value ? (
        <button
          type="button"
          className="search-clear"
          aria-label="清除搜索"
          onClick={() => onChange('')}
        >
          <Icon name="x" size={14} />
        </button>
      ) : null}
    </div>
  )
}

function RowActions({
  to,
  busy,
  pending,
  onDelete,
}: {
  to: string
  busy: boolean
  pending: boolean
  onDelete: () => void
}) {
  return (
    <div className="admin-actions">
      {busy ? (
        <span className="btn btn-small btn-ghost admin-link-disabled" aria-disabled="true">
          打开
        </span>
      ) : (
        <Link className="btn btn-small btn-ghost" to={to}>
          打开
        </Link>
      )}
      <button
        type="button"
        className="btn btn-small btn-danger-ghost"
        disabled={pending}
        onClick={onDelete}
      >
        {busy ? '删除中…' : '删除'}
      </button>
    </div>
  )
}

function OverviewCards({ data }: { data: AdminOverview }) {
  const metrics = [
    {
      label: '成员',
      value: formatCount(data.members),
      hint: `含 ${formatCount(data.admins)} 名管理员`,
    },
    {
      label: '题库',
      value: formatCount(data.banks),
      hint: `公开 ${formatCount(data.publicBanks)} 个`,
    },
    {
      label: '讲义',
      value: formatCount(data.notes),
      hint: `公开 ${formatCount(data.publicNotes)} 份`,
    },
    {
      label: '题目',
      value: formatCount(data.questions),
      hint: '全部题库合计',
    },
    {
      label: '资源',
      value: formatCount(data.resources),
      hint: `${formatBytes(data.resourceBytes)} 总大小`,
    },
  ]

  return (
    <div className="admin-metrics">
      {metrics.map((metric) => (
        <div className="card admin-metric" key={metric.label}>
          <p className="admin-metric-label">{metric.label}</p>
          <p className="admin-metric-value">{metric.value}</p>
          <p className="admin-metric-hint muted">{metric.hint}</p>
        </div>
      ))}
    </div>
  )
}

function BanksPanel({ isAdmin }: { isAdmin: boolean }) {
  const queryClient = useQueryClient()
  const [query, setQuery] = useState('')
  const banksQuery = useQuery({
    queryKey: ['admin', 'banks'],
    queryFn: api.adminBanks,
    enabled: isAdmin,
    staleTime: 60_000,
  })
  const deleteMutation = useMutation({
    mutationFn: (bankId: string) => api.adminDeleteBank(bankId),
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: ['admin', 'banks'] })
      void queryClient.invalidateQueries({ queryKey: ['admin', 'overview'] })
    },
  })

  const banks = banksQuery.data ?? EMPTY_BANKS
  const normalizedQuery = query.trim().toLowerCase()
  const filtered = normalizedQuery
    ? banks.filter((bank) =>
        matches(normalizedQuery, [bank.name, bank.ownerName, ...(bank.tags ?? [])]),
      )
    : banks
  const countText = normalizedQuery
    ? `${formatCount(filtered.length)} / ${formatCount(banks.length)} 个`
    : `${formatCount(banks.length)} 个`

  function confirmDelete(bank: Bank) {
    if (!window.confirm(`删除题库「${bank.name}」？删除后无法恢复。`)) return
    deleteMutation.mutate(bank.id)
  }

  return (
    <section className="card admin-panel" aria-labelledby="admin-tab-banks">
      <div className="admin-toolbar">
        <AdminSearch
          value={query}
          onChange={setQuery}
          placeholder="搜索题库名称、作者或标签…"
          label="搜索题库"
        />
        <span className="muted admin-count">{countText}</span>
      </div>

      {banksQuery.isPending ? <Loading /> : null}
      {banksQuery.isError ? <ErrorNote message={adminErrorMessage(banksQuery.error)} /> : null}
      {deleteMutation.isError ? (
        <ErrorNote message={adminErrorMessage(deleteMutation.error)} />
      ) : null}

      {banksQuery.data ? (
        banks.length === 0 ? (
          <EmptyState title="还没有题库" hint="班级里还没有创建任何题库。" />
        ) : filtered.length === 0 ? (
          <EmptyState title="没有匹配的题库" hint="换个关键词，或清空搜索再看看。">
            <button type="button" className="btn btn-small btn-ghost" onClick={() => setQuery('')}>
              清除搜索
            </button>
          </EmptyState>
        ) : (
          <div className="admin-table-wrap">
            <table className="admin-table">
              <caption className="admin-caption">
                班级里的全部题库：名称、创建者、可见性、题数、创建时间与管理操作
              </caption>
              <thead>
                <tr>
                  <th scope="col">名称</th>
                  <th scope="col">创建者</th>
                  <th scope="col">可见性</th>
                  <th scope="col" className="admin-num">
                    题数
                  </th>
                  <th scope="col">创建时间</th>
                  <th scope="col" className="admin-actions-head">
                    操作
                  </th>
                </tr>
              </thead>
              <tbody>
                {filtered.map((bank) => {
                  const busy = deleteMutation.isPending && deleteMutation.variables === bank.id
                  const owner = ownerLabel(bank.ownerName)
                  return (
                    <tr key={bank.id}>
                      <td className="admin-cell-main">
                        <span className="admin-name" title={bank.name}>
                          {bank.name}
                        </span>
                      </td>
                      <td data-label="创建者">
                        <span className="admin-author" title={owner}>
                          {owner}
                        </span>
                      </td>
                      <td data-label="可见性">
                        <VisibilityBadge value={bank.visibility} />
                      </td>
                      <td className="admin-num" data-label="题数">
                        {formatCount(bank.questionCount)}
                      </td>
                      <td className="admin-date" data-label="创建时间">
                        {dateLabel(bank.createdAt)}
                      </td>
                      <td className="admin-actions-cell" data-label="操作">
                        <RowActions
                          to={`/banks/${bank.id}`}
                          busy={busy}
                          pending={deleteMutation.isPending}
                          onDelete={() => confirmDelete(bank)}
                        />
                      </td>
                    </tr>
                  )
                })}
              </tbody>
            </table>
          </div>
        )
      ) : null}
    </section>
  )
}

function NotesPanel({ isAdmin }: { isAdmin: boolean }) {
  const queryClient = useQueryClient()
  const [query, setQuery] = useState('')
  const notesQuery = useQuery({
    queryKey: ['admin', 'notes'],
    queryFn: api.adminNotes,
    enabled: isAdmin,
    staleTime: 60_000,
  })
  const deleteMutation = useMutation({
    mutationFn: (noteId: string) => api.adminDeleteNote(noteId),
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: ['admin', 'notes'] })
      void queryClient.invalidateQueries({ queryKey: ['admin', 'overview'] })
    },
  })

  const notes = notesQuery.data ?? EMPTY_NOTES
  const normalizedQuery = query.trim().toLowerCase()
  const filtered = normalizedQuery
    ? notes.filter((note) =>
        matches(normalizedQuery, [note.title, note.ownerName, ...(note.tags ?? [])]),
      )
    : notes
  const countText = normalizedQuery
    ? `${formatCount(filtered.length)} / ${formatCount(notes.length)} 份`
    : `${formatCount(notes.length)} 份`

  function confirmDelete(note: NoteSummary) {
    if (!window.confirm(`删除讲义「${note.title}」？删除后无法恢复。`)) return
    deleteMutation.mutate(note.id)
  }

  return (
    <section className="card admin-panel" aria-labelledby="admin-tab-notes">
      <div className="admin-toolbar">
        <AdminSearch
          value={query}
          onChange={setQuery}
          placeholder="搜索讲义标题、作者或标签…"
          label="搜索讲义"
        />
        <span className="muted admin-count">{countText}</span>
      </div>

      {notesQuery.isPending ? <Loading /> : null}
      {notesQuery.isError ? <ErrorNote message={adminErrorMessage(notesQuery.error)} /> : null}
      {deleteMutation.isError ? (
        <ErrorNote message={adminErrorMessage(deleteMutation.error)} />
      ) : null}

      {notesQuery.data ? (
        notes.length === 0 ? (
          <EmptyState title="还没有讲义" hint="班级里还没有创建任何讲义。" />
        ) : filtered.length === 0 ? (
          <EmptyState title="没有匹配的讲义" hint="换个关键词，或清空搜索再看看。">
            <button type="button" className="btn btn-small btn-ghost" onClick={() => setQuery('')}>
              清除搜索
            </button>
          </EmptyState>
        ) : (
          <div className="admin-table-wrap">
            <table className="admin-table">
              <caption className="admin-caption">
                班级里的全部讲义：标题、作者、可见性、节数、更新时间与管理操作
              </caption>
              <thead>
                <tr>
                  <th scope="col">标题</th>
                  <th scope="col">作者</th>
                  <th scope="col">可见性</th>
                  <th scope="col" className="admin-num">
                    节数
                  </th>
                  <th scope="col">更新时间</th>
                  <th scope="col" className="admin-actions-head">
                    操作
                  </th>
                </tr>
              </thead>
              <tbody>
                {filtered.map((note) => {
                  const busy = deleteMutation.isPending && deleteMutation.variables === note.id
                  const owner = ownerLabel(note.ownerName)
                  return (
                    <tr key={note.id}>
                      <td className="admin-cell-main">
                        <span className="admin-name" title={note.title}>
                          {note.title}
                        </span>
                      </td>
                      <td data-label="作者">
                        <span className="admin-author" title={owner}>
                          {owner}
                        </span>
                      </td>
                      <td data-label="可见性">
                        <VisibilityBadge value={note.visibility} />
                      </td>
                      <td className="admin-num" data-label="节数">
                        {note.sectionCount === undefined ? '—' : formatCount(note.sectionCount)}
                      </td>
                      <td className="admin-date" data-label="更新时间">
                        {dateLabel(note.updatedAt)}
                      </td>
                      <td className="admin-actions-cell" data-label="操作">
                        <RowActions
                          to={`/notes/${note.id}`}
                          busy={busy}
                          pending={deleteMutation.isPending}
                          onDelete={() => confirmDelete(note)}
                        />
                      </td>
                    </tr>
                  )
                })}
              </tbody>
            </table>
          </div>
        )
      ) : null}
    </section>
  )
}

function ResourcesPanel({ isAdmin }: { isAdmin: boolean }) {
  const queryClient = useQueryClient()
  const [query, setQuery] = useState('')
  const resourcesQuery = useQuery({
    queryKey: ['admin', 'resources'],
    queryFn: api.adminResources,
    enabled: isAdmin,
    staleTime: 60_000,
  })
  const deleteMutation = useMutation({
    mutationFn: (resourceId: string) => api.adminDeleteResource(resourceId),
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: ['admin', 'resources'] })
      void queryClient.invalidateQueries({ queryKey: ['admin', 'overview'] })
    },
  })

  const resources = resourcesQuery.data ?? EMPTY_RESOURCES
  const normalizedQuery = query.trim().toLowerCase()
  const filtered = normalizedQuery
    ? resources.filter((item) =>
        matches(normalizedQuery, [
          item.name,
          item.ownerName,
          item.fileName,
          ...(item.tags ?? []),
        ]),
      )
    : resources
  const countText = normalizedQuery
    ? `${formatCount(filtered.length)} / ${formatCount(resources.length)} 个`
    : `${formatCount(resources.length)} 个`

  function confirmDelete(item: ResourceItem) {
    if (!window.confirm(`删除资源「${item.name}」？删除后无法恢复。`)) return
    deleteMutation.mutate(item.id)
  }

  return (
    <section className="card admin-panel" aria-labelledby="admin-tab-resources">
      <div className="admin-toolbar">
        <AdminSearch
          value={query}
          onChange={setQuery}
          placeholder="搜索名称、作者、文件名或标签…"
          label="搜索资源"
        />
        <span className="muted admin-count">{countText}</span>
      </div>

      {resourcesQuery.isPending ? <Loading /> : null}
      {resourcesQuery.isError ? (
        <ErrorNote message={adminErrorMessage(resourcesQuery.error)} />
      ) : null}
      {deleteMutation.isError ? (
        <ErrorNote message={adminErrorMessage(deleteMutation.error)} />
      ) : null}

      {resourcesQuery.data ? (
        resources.length === 0 ? (
          <EmptyState title="还没有资源" hint="班级里还没有上传任何资源。" />
        ) : filtered.length === 0 ? (
          <EmptyState title="没有匹配的资源" hint="换个关键词，或清空搜索再看看。">
            <button type="button" className="btn btn-small btn-ghost" onClick={() => setQuery('')}>
              清除搜索
            </button>
          </EmptyState>
        ) : (
          <div className="admin-table-wrap">
            <table className="admin-table">
              <caption className="admin-caption">
                班级里的全部资源：名称、作者、大小、类型、上传时间与管理操作
              </caption>
              <thead>
                <tr>
                  <th scope="col">名称</th>
                  <th scope="col">作者</th>
                  <th scope="col" className="admin-num">
                    大小
                  </th>
                  <th scope="col">类型</th>
                  <th scope="col">上传时间</th>
                  <th scope="col" className="admin-actions-head">
                    操作
                  </th>
                </tr>
              </thead>
              <tbody>
                {filtered.map((item) => {
                  const busy = deleteMutation.isPending && deleteMutation.variables === item.id
                  const owner = ownerLabel(item.ownerName)
                  return (
                    <tr key={item.id}>
                      <td className="admin-cell-main">
                        <span className="admin-name" title={item.name}>
                          {item.name}
                        </span>
                      </td>
                      <td data-label="作者">
                        <span className="admin-author" title={owner}>
                          {owner}
                        </span>
                      </td>
                      <td className="admin-num" data-label="大小">
                        {formatBytes(item.sizeBytes)}
                      </td>
                      <td data-label="类型">{RESOURCE_KIND_LABELS[item.previewKind]}</td>
                      <td className="admin-date" data-label="上传时间">
                        {dateLabel(item.createdAt)}
                      </td>
                      <td className="admin-actions-cell" data-label="操作">
                        <RowActions
                          to={`/resources/${item.id}`}
                          busy={busy}
                          pending={deleteMutation.isPending}
                          onDelete={() => confirmDelete(item)}
                        />
                      </td>
                    </tr>
                  )
                })}
              </tbody>
            </table>
          </div>
        )
      ) : null}
    </section>
  )
}

function MembersPanel({ isAdmin }: { isAdmin: boolean }) {
  const [query, setQuery] = useState('')
  const membersQuery = useQuery({
    queryKey: ['admin', 'members'],
    queryFn: api.adminMembers,
    enabled: isAdmin,
    staleTime: 60_000,
  })

  const members = membersQuery.data ?? EMPTY_MEMBERS
  const normalizedQuery = query.trim().toLowerCase()
  const filtered = members
    .filter((member) => matches(normalizedQuery, [member.displayName, member.id]))
    .sort((a, b) => a.displayName.localeCompare(b.displayName, 'zh-CN') || a.id.localeCompare(b.id))
  const countText = normalizedQuery
    ? `${formatCount(filtered.length)} / ${formatCount(members.length)} 人`
    : `${formatCount(members.length)} 人`

  return (
    <section className="card admin-panel" aria-labelledby="admin-tab-members">
      <div className="admin-toolbar">
        <AdminSearch
          value={query}
          onChange={setQuery}
          placeholder="搜索显示名或 Discord ID…"
          label="搜索成员"
        />
        <span className="muted admin-count">{countText}</span>
      </div>

      {membersQuery.isPending ? <Loading /> : null}
      {membersQuery.isError ? <ErrorNote message={adminErrorMessage(membersQuery.error)} /> : null}

      {membersQuery.data ? (
        members.length === 0 ? (
          <EmptyState title="还没有成员" hint="班级里还没有已注册的成员。" />
        ) : filtered.length === 0 ? (
          <EmptyState title="没有匹配的成员" hint="换个显示名或 ID，或清空搜索再看看。">
            <button type="button" className="btn btn-small btn-ghost" onClick={() => setQuery('')}>
              清除搜索
            </button>
          </EmptyState>
        ) : (
          <div className="admin-table-wrap">
            <table className="admin-table">
              <caption className="admin-caption">
                班级里的全部成员：头像、显示名、Discord ID 与管理员身份
              </caption>
              <thead>
                <tr>
                  <th scope="col">成员</th>
                  <th scope="col">Discord ID</th>
                  <th scope="col">身份</th>
                </tr>
              </thead>
              <tbody>
                {filtered.map((member) => (
                  <tr key={member.id}>
                    <td className="admin-cell-main">
                      <div className="admin-member">
                        <Avatar name={member.displayName} src={member.avatarUrl} size="sm" />
                        <span className="admin-member-name" title={member.displayName}>
                          {member.displayName}
                        </span>
                      </div>
                    </td>
                    <td data-label="Discord ID">
                      <code className="admin-member-id" title={member.id}>
                        {member.id}
                      </code>
                    </td>
                    <td data-label="身份">
                      <span className={member.isAdmin ? 'badge' : 'badge badge-quiet'}>
                        {member.isAdmin ? '管理员' : '成员'}
                      </span>
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )
      ) : null}
    </section>
  )
}

export function AdminPage() {
  const { user, isLoading: authLoading } = useAuth()
  const isAdmin = user?.isAdmin === true
  const [tab, setTab] = useState<AdminTab>('banks')
  const overviewQuery = useQuery({
    queryKey: ['admin', 'overview'],
    queryFn: api.adminOverview,
    enabled: isAdmin,
    staleTime: 60_000,
  })

  return (
    <div>
      <header className="page-header">
        <div className="page-heading">
          <p className="eyebrow">班级</p>
          <h1>管理</h1>
          <p className="page-sub">班级里的全部内容，包括私有题库和讲义。</p>
        </div>
        {isAdmin ? (
          <div className="header-actions">
            <Link className="btn btn-ghost" to="/analytics">
              <Icon name="chart" size={16} />
              访问分析
            </Link>
          </div>
        ) : null}
      </header>

      {authLoading ? <Loading /> : null}

      {!authLoading && !isAdmin ? (
        <EmptyState
          title="只有班级管理员能打开管理界面"
          hint="需要管理班级内容时，请联系班级管理员。"
        />
      ) : null}

      {!authLoading && isAdmin ? (
        <div className="admin-stack">
          {overviewQuery.isPending ? <Loading /> : null}
          {overviewQuery.isError ? (
            <ErrorNote message={adminErrorMessage(overviewQuery.error)} />
          ) : null}
          {overviewQuery.data ? <OverviewCards data={overviewQuery.data} /> : null}

          <div className="segmented admin-tabs" role="group" aria-label="管理内容">
            {TABS.map((item) => (
              <button
                key={item.key}
                id={`admin-tab-${item.key}`}
                type="button"
                className={tab === item.key ? 'segment active' : 'segment'}
                aria-pressed={tab === item.key}
                onClick={() => setTab(item.key)}
              >
                {item.label}
              </button>
            ))}
          </div>

          {tab === 'banks' ? <BanksPanel isAdmin={isAdmin} /> : null}
          {tab === 'notes' ? <NotesPanel isAdmin={isAdmin} /> : null}
          {tab === 'resources' ? <ResourcesPanel isAdmin={isAdmin} /> : null}
          {tab === 'members' ? <MembersPanel isAdmin={isAdmin} /> : null}
        </div>
      ) : null}
    </div>
  )
}
