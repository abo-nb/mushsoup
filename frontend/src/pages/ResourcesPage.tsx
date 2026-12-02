import { useEffect, useMemo, useRef, useState } from 'react'
import type { ChangeEvent, FormEvent, MouseEvent } from 'react'
import { Link } from 'react-router-dom'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { api, errorMessage } from '../api'
import type { ResourceItem } from '../api'
import { Icon } from '../components/Icon'
import { EmptyState, ErrorNote, Loading } from '../components/Ui'
import { formatDate, parseTags } from '../format'
import { sortNatural } from '../natural-sort'

const MAX_UPLOAD_BYTES = 50 * 1024 * 1024
const ACCEPT =
  '.pdf,.doc,.docx,.ppt,.pptx,.xls,.xlsx,.txt,.md,.zip,image/*'
const EMPTY_RESOURCES: ResourceItem[] = []

interface UploadErrors {
  file?: string
  name?: string
  tags?: string
}

function formatBytes(bytes: number): string {
  if (!Number.isFinite(bytes) || bytes <= 0) return '0 B'
  const units = ['B', 'KB', 'MB', 'GB']
  const exponent = Math.min(
    units.length - 1,
    Math.max(0, Math.floor(Math.log(bytes) / Math.log(1024))),
  )
  const value = bytes / 1024 ** exponent
  const digits = exponent === 0 || value >= 10 ? 0 : 1
  return `${value.toFixed(digits)} ${units[exponent]}`
}

function fileKindLabel(item: ResourceItem): string {
  const match = /\.([^.\\/]+)$/.exec(item.fileName.trim())
  const extension = match?.[1]?.toUpperCase() ?? ''
  if (extension && extension.length <= 8) return extension
  if (item.previewKind === 'pdf') return 'PDF'
  if (item.previewKind === 'image') return '图片'
  return '文件'
}

function baseName(fileName: string): string {
  const stripped = fileName.replace(/\.[^./\\]+$/, '').trim()
  return (stripped || fileName.trim()).slice(0, 80)
}

function ownerLabel(item: ResourceItem): string {
  return item.ownerName?.trim() || '同班同学'
}

function previewTags(tags: string[]): string[] {
  const seen = new Set<string>()
  const values: string[] = []
  for (const raw of tags) {
    const tag = raw.trim()
    if (!tag || seen.has(tag)) continue
    seen.add(tag)
    values.push(tag)
  }
  return values
}

export function ResourcesPage() {
  const queryClient = useQueryClient()
  const [query, setQuery] = useState('')
  const [selectedTags, setSelectedTags] = useState<string[]>([])
  const [uploadOpen, setUploadOpen] = useState(false)
  const [file, setFile] = useState<File | null>(null)
  const [name, setName] = useState('')
  const [description, setDescription] = useState('')
  const [tagsText, setTagsText] = useState('')
  const [progress, setProgress] = useState(0)
  const [uploadError, setUploadError] = useState('')
  const [fieldErrors, setFieldErrors] = useState<UploadErrors>({})
  const dialogRef = useRef<HTMLDialogElement | null>(null)
  const fileInputRef = useRef<HTMLInputElement | null>(null)
  const nameInputRef = useRef<HTMLInputElement | null>(null)
  const tagsInputRef = useRef<HTMLInputElement | null>(null)

  const resourcesQuery = useQuery({
    queryKey: ['resources'],
    queryFn: api.resources,
    staleTime: 60_000,
  })
  const resources = resourcesQuery.data ?? EMPTY_RESOURCES

  const uploadMutation = useMutation({
    mutationFn: (form: FormData) => api.uploadResource(form, setProgress),
    onSuccess: () => {
      dialogRef.current?.close()
      setUploadOpen(false)
      resetUploadForm()
      void queryClient.invalidateQueries({ queryKey: ['resources'] })
    },
    onError: (cause) => {
      setProgress(0)
      setUploadError(errorMessage(cause))
    },
  })

  useEffect(() => {
    const dialog = dialogRef.current
    if (!dialog) return

    if (uploadOpen && !dialog.open) {
      dialog.showModal()
    } else if (!uploadOpen && dialog.open) {
      dialog.close()
    }
  }, [uploadOpen])

  useEffect(() => {
    const dialog = dialogRef.current
    if (!dialog) return

    function handleCancel(event: Event) {
      event.preventDefault()
      if (!uploadMutation.isPending) setUploadOpen(false)
    }

    dialog.addEventListener('cancel', handleCancel)
    return () => dialog.removeEventListener('cancel', handleCancel)
  }, [uploadMutation.isPending])

  const allTags = useMemo(() => {
    const seen = new Set<string>()
    for (const item of resources) {
      for (const raw of item.tags) {
        const tag = raw.trim()
        if (tag) seen.add(tag)
      }
    }
    return sortNatural([...seen])
  }, [resources])

  const normalizedQuery = query.trim().toLowerCase()
  const filtered = useMemo(() => {
    return resources.filter((item) => {
      const tags = item.tags.map((tag) => tag.trim())
      if (!selectedTags.every((tag) => tags.includes(tag))) return false
      if (!normalizedQuery) return true
      return [
        item.name,
        item.description ?? '',
        item.fileName,
        item.ownerName?.trim() || '同班同学',
        ...tags,
      ]
        .join('\n')
        .toLowerCase()
        .includes(normalizedQuery)
    })
  }, [resources, selectedTags, normalizedQuery])

  const hasFilters = query.trim().length > 0 || selectedTags.length > 0

  function toggleTag(tag: string) {
    setSelectedTags((current) =>
      current.includes(tag) ? current.filter((value) => value !== tag) : [...current, tag],
    )
  }

  function clearFilters() {
    setQuery('')
    setSelectedTags([])
  }

  function openUploadDialog() {
    setUploadError('')
    setFieldErrors({})
    setUploadOpen(true)
  }

  function closeUploadDialog() {
    if (uploadMutation.isPending) return
    setUploadOpen(false)
  }

  function resetUploadForm() {
    setFile(null)
    setName('')
    setDescription('')
    setTagsText('')
    setProgress(0)
    setUploadError('')
    setFieldErrors({})
    if (fileInputRef.current) fileInputRef.current.value = ''
  }

  function handleFileChange(event: ChangeEvent<HTMLInputElement>) {
    const picked = event.target.files?.[0] ?? null
    setUploadError('')
    setProgress(0)
    setFieldErrors((current) => ({ ...current, file: undefined, name: undefined }))

    if (!picked) {
      setFile(null)
      return
    }

    if (picked.size > MAX_UPLOAD_BYTES) {
      event.target.value = ''
      setFile(null)
      setFieldErrors((current) => ({ ...current, file: '文件不能超过 50MB' }))
      return
    }

    setFile(picked)
    setName(baseName(picked.name))
  }

  function validateUpload(): UploadErrors {
    const errors: UploadErrors = {}

    if (!file) {
      errors.file = '请选择要上传的文件'
    } else if (file.size > MAX_UPLOAD_BYTES) {
      errors.file = '文件不能超过 50MB'
    }

    const trimmedName = name.trim()
    if (!trimmedName) {
      errors.name = '给资源起个名字'
    } else if (trimmedName.length > 80) {
      errors.name = '名称不能超过 80 字'
    }

    const tags = parseTags(tagsText)
    if (tags.length === 0) {
      errors.tags = '至少填一个标签'
    } else if (tags.length > 10) {
      errors.tags = '标签最多 10 个'
    } else {
      const tooLong = tags.find((tag) => tag.length > 20)
      if (tooLong) errors.tags = `标签「${tooLong}」超过 20 字`
    }

    return errors
  }

  function submitUpload(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (uploadMutation.isPending) return

    const errors = validateUpload()
    setFieldErrors(errors)
    setUploadError('')

    if (errors.file || errors.name || errors.tags) {
      const target = errors.file
        ? fileInputRef.current
        : errors.name
          ? nameInputRef.current
          : tagsInputRef.current
      target?.focus()
      return
    }

    if (!file) return

    const body = new FormData()
    body.append('file', file)
    body.append('name', name.trim())
    body.append('description', description.trim())
    for (const tag of parseTags(tagsText)) body.append('tags', tag)

    setProgress(0)
    uploadMutation.mutate(body)
  }

  function handleUploadBackdrop(event: MouseEvent<HTMLDialogElement>) {
    if (event.target !== dialogRef.current) return
    if (uploadMutation.isPending) return
    setUploadOpen(false)
  }

  return (
    <div>
      <header className="page-header">
        <div className="page-heading">
          <h1>资源</h1>
          <p className="page-sub">班里的讲义、试卷和资料，上传后所有人可见。</p>
        </div>
        <div className="header-actions">
          <button type="button" className="btn btn-primary" onClick={openUploadDialog}>
            <Icon name="upload" size={16} />
            上传资源
          </button>
        </div>
      </header>

      {resourcesQuery.isPending ? <Loading /> : null}
      {resourcesQuery.isError ? (
        <ErrorNote message={errorMessage(resourcesQuery.error)} />
      ) : null}

      {resourcesQuery.data ? (
        <>
          <div className="resource-toolbar">
            <div className="search-field resource-search">
              <Icon name="search" size={16} className="search-field-icon" />
              <input
                type="search"
                className="input search-input"
                placeholder="搜索名称、描述、标签、文件名或作者…"
                aria-label="搜索资源"
                value={query}
                onChange={(event) => setQuery(event.target.value)}
              />
              {query ? (
                <button
                  type="button"
                  className="search-clear"
                  aria-label="清除搜索"
                  onClick={() => setQuery('')}
                >
                  <Icon name="x" size={14} />
                </button>
              ) : null}
            </div>

            {allTags.length > 0 || hasFilters ? (
              <div className="resource-filter">
                {allTags.length > 0 ? (
                  <>
                    <span className="resource-filter-label">标签</span>
                    <div className="resource-tag-list" role="group" aria-label="按标签筛选">
                      {allTags.map((tag) => (
                        <button
                          key={tag}
                          type="button"
                          className="resource-tag-chip"
                          aria-pressed={selectedTags.includes(tag)}
                          onClick={() => toggleTag(tag)}
                        >
                          {tag}
                        </button>
                      ))}
                    </div>
                  </>
                ) : null}
                {hasFilters ? (
                  <button
                    type="button"
                    className="btn btn-small btn-ghost resource-filter-clear"
                    onClick={clearFilters}
                  >
                    清除
                  </button>
                ) : null}
              </div>
            ) : null}
          </div>

          {filtered.length > 0 ? (
            <div className="resource-grid">
              {filtered.map((item) => {
                const tags = previewTags(item.tags)
                const visibleTags = tags.slice(0, 4)
                const owner = ownerLabel(item)
                const created = formatDate(item.createdAt)
                return (
                  <Link key={item.id} to={`/resources/${item.id}`} className="resource-card">
                    <div className="resource-card-head">
                      <h2>{item.name}</h2>
                      {item.previewKind === 'pdf' ? (
                        <span className="resource-kind-badge">PDF</span>
                      ) : null}
                    </div>
                    {item.description ? (
                      <p className="resource-card-desc">{item.description}</p>
                    ) : null}
                    {visibleTags.length > 0 ? (
                      <div className="resource-card-tags">
                        {visibleTags.map((tag) => (
                          <span key={tag} className="tag-pill">
                            {tag}
                          </span>
                        ))}
                        {tags.length > visibleTags.length ? (
                          <span className="tag-pill">+{tags.length - visibleTags.length}</span>
                        ) : null}
                      </div>
                    ) : null}
                    <div className="resource-card-meta">
                      <span>
                        {fileKindLabel(item)} · {formatBytes(item.sizeBytes)}
                      </span>
                      <span className="resource-card-by" title={owner}>
                        {created ? `${owner} · ${created}` : owner}
                      </span>
                    </div>
                  </Link>
                )
              })}
            </div>
          ) : null}

          {resources.length === 0 ? (
            <EmptyState
              title="还没有资源"
              hint="上传班里的讲义、试卷或资料，所有人就能在这里看到。"
            >
              <button type="button" className="btn btn-primary" onClick={openUploadDialog}>
                <Icon name="upload" size={16} />
                上传第一个资源
              </button>
            </EmptyState>
          ) : null}

          {resources.length > 0 && filtered.length === 0 ? (
            <EmptyState title="没有匹配的资源" hint="换个关键词，或清除标签筛选再看看。">
              <button
                type="button"
                className="btn btn-small btn-ghost"
                onClick={clearFilters}
              >
                清除筛选
              </button>
            </EmptyState>
          ) : null}
        </>
      ) : null}

      <dialog
        ref={dialogRef}
        className="resource-dialog"
        aria-labelledby="resource-upload-title"
        aria-describedby="resource-upload-hint"
        onClick={handleUploadBackdrop}
      >
        <form
          className="resource-dialog-form"
          onSubmit={submitUpload}
          noValidate
        >
          <header className="resource-dialog-head">
            <p className="eyebrow">上传</p>
            <h2 id="resource-upload-title">上传资源</h2>
            <p className="muted resource-dialog-context" id="resource-upload-hint">
              上传后班里的所有人就能看到。
            </p>
          </header>

          <div className="field">
            <label htmlFor="resource-file">文件</label>
            <input
              ref={fileInputRef}
              id="resource-file"
              className="input resource-file-input"
              type="file"
              accept={ACCEPT}
              required
              disabled={uploadMutation.isPending}
              aria-invalid={fieldErrors.file ? true : undefined}
              aria-describedby={
                fieldErrors.file
                  ? 'resource-file-hint resource-file-error'
                  : 'resource-file-hint'
              }
              onChange={handleFileChange}
            />
            <p className="form-hint" id="resource-file-hint">
              单个文件最大 50MB，PDF 可在线预览。
            </p>
            {file ? (
              <p className="resource-file-selected">
                已选择：{file.name} · {formatBytes(file.size)}
              </p>
            ) : null}
            {fieldErrors.file ? (
              <p id="resource-file-error" className="resource-field-error" role="alert">
                {fieldErrors.file}
              </p>
            ) : null}
          </div>

          <div className="field">
            <label htmlFor="resource-name">名称</label>
            <input
              ref={nameInputRef}
              id="resource-name"
              className="input"
              type="text"
              autoComplete="off"
              maxLength={80}
              required
              disabled={uploadMutation.isPending}
              value={name}
              aria-invalid={fieldErrors.name ? true : undefined}
              aria-describedby={fieldErrors.name ? 'resource-name-error' : undefined}
              onChange={(event) => {
                setName(event.target.value)
                setUploadError('')
                if (fieldErrors.name) {
                  setFieldErrors((current) => ({ ...current, name: undefined }))
                }
              }}
            />
            {fieldErrors.name ? (
              <p id="resource-name-error" className="resource-field-error" role="alert">
                {fieldErrors.name}
              </p>
            ) : null}
          </div>

          <div className="field">
            <label htmlFor="resource-description">描述</label>
            <textarea
              id="resource-description"
              className="textarea resource-dialog-textarea"
              rows={3}
              maxLength={500}
              disabled={uploadMutation.isPending}
              value={description}
              aria-describedby="resource-description-hint"
              onChange={(event) => {
                setDescription(event.target.value)
                setUploadError('')
              }}
            />
            <p className="form-hint" id="resource-description-hint">
              可选，最多 500 字。
            </p>
          </div>

          <div className="field">
            <label htmlFor="resource-tags">标签</label>
            <input
              ref={tagsInputRef}
              id="resource-tags"
              className="input"
              type="text"
              autoComplete="off"
              placeholder="例如：物理, 期中, 复习"
              required
              disabled={uploadMutation.isPending}
              value={tagsText}
              aria-invalid={fieldErrors.tags ? true : undefined}
              aria-describedby={
                fieldErrors.tags
                  ? 'resource-tags-hint resource-tags-error'
                  : 'resource-tags-hint'
              }
              onChange={(event) => {
                setTagsText(event.target.value)
                setUploadError('')
                if (fieldErrors.tags) {
                  setFieldErrors((current) => ({ ...current, tags: undefined }))
                }
              }}
            />
            <p className="form-hint" id="resource-tags-hint">
              用逗号分隔，1–10 个，每个不超过 20 字。
            </p>
            {fieldErrors.tags ? (
              <p id="resource-tags-error" className="resource-field-error" role="alert">
                {fieldErrors.tags}
              </p>
            ) : null}
          </div>

          {uploadError ? <ErrorNote message={uploadError} /> : null}

          {uploadMutation.isPending ? (
            <div className="resource-upload-progress-row">
              <progress
                className="resource-upload-progress"
                max={100}
                value={progress}
                aria-label="上传进度"
              />
              <p className="resource-upload-progress-text" role="status">
                正在上传 {progress}%
              </p>
            </div>
          ) : null}

          <div className="form-actions resource-dialog-actions">
            <button
              type="button"
              className="btn btn-ghost"
              onClick={closeUploadDialog}
              disabled={uploadMutation.isPending}
            >
              取消
            </button>
            <button
              type="submit"
              className="btn btn-primary"
              disabled={uploadMutation.isPending}
            >
              {uploadMutation.isPending ? `上传中 ${progress}%` : '上传'}
            </button>
          </div>
        </form>
      </dialog>
    </div>
  )
}
