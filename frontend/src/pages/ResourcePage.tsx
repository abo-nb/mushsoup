import { Link, useNavigate, useParams } from 'react-router-dom'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { api, errorMessage } from '../api'
import type { ResourceItem } from '../api'
import { Icon } from '../components/Icon'
import { ErrorNote, Loading } from '../components/Ui'
import { formatDate } from '../format'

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

function detailTags(tags: string[]): string[] {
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

function MissingResource() {
  return (
    <div>
      <Link to="/resources" className="back-link">
        ← 返回资源列表
      </Link>
      <p className="resource-missing">资源不存在或已被删除</p>
    </div>
  )
}

export function ResourcePage() {
  const { resourceId } = useParams<{ resourceId: string }>()
  const id = resourceId ?? ''
  const navigate = useNavigate()
  const queryClient = useQueryClient()

  const resourceQuery = useQuery({
    queryKey: ['resource', id],
    queryFn: () => api.resource(id),
    enabled: Boolean(id),
    retry: false,
    staleTime: 60_000,
  })

  const deleteMutation = useMutation({
    mutationFn: (targetId: string) => api.deleteResource(targetId),
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: ['resources'] })
      queryClient.removeQueries({ queryKey: ['resource', id] })
      navigate('/resources')
    },
  })

  if (!id) return <MissingResource />
  if (resourceQuery.isPending) return <Loading full label="正在载入资源…" />
  if (resourceQuery.isError || !resourceQuery.data) return <MissingResource />

  const item = resourceQuery.data
  const tags = detailTags(item.tags)
  const owner = item.ownerName?.trim() || '同班同学'
  const created = formatDate(item.createdAt)

  function confirmDelete(target: ResourceItem) {
    if (!window.confirm('删除这个资源？')) return
    deleteMutation.mutate(target.id)
  }

  return (
    <div className="resource-detail">
      <Link to="/resources" className="back-link">
        ← 返回资源列表
      </Link>

      <header className="page-header resource-detail-head">
        <div className="page-heading">
          <p className="eyebrow">资源</p>
          <h1>{item.name}</h1>
          {item.description ? <p className="page-sub">{item.description}</p> : null}
          {tags.length > 0 ? (
            <div className="resource-detail-tags">
              {tags.map((tag) => (
                <span key={tag} className="tag-pill">
                  {tag}
                </span>
              ))}
            </div>
          ) : null}
          <dl className="resource-meta">
            <div>
              <dt>作者</dt>
              <dd>{owner}</dd>
            </div>
            <div>
              <dt>文件类型</dt>
              <dd title={item.contentType}>{fileKindLabel(item)}</dd>
            </div>
            <div>
              <dt>大小</dt>
              <dd>{formatBytes(item.sizeBytes)}</dd>
            </div>
            {created ? (
              <div>
                <dt>上传时间</dt>
                <dd>{created}</dd>
              </div>
            ) : null}
            <div>
              <dt>原始文件名</dt>
              <dd className="resource-meta-file">{item.fileName}</dd>
            </div>
          </dl>
        </div>

        <div className="header-actions">
          <a
            href={api.resourceContentUrl(item.id, true)}
            download={item.fileName}
            className="btn btn-primary"
          >
            下载
          </a>
          {item.isMine ? (
            <button
              type="button"
              className="btn btn-ghost resource-delete"
              onClick={() => confirmDelete(item)}
              disabled={deleteMutation.isPending}
            >
              {deleteMutation.isPending ? '删除中…' : '删除'}
            </button>
          ) : null}
        </div>
      </header>

      {deleteMutation.isError ? (
        <ErrorNote message={errorMessage(deleteMutation.error)} />
      ) : null}

      <section className="resource-preview" aria-label="资源预览">
        {item.previewKind === 'pdf' ? (
          <iframe
            className="resource-pdf"
            src={api.resourceContentUrl(item.id)}
            title={item.name}
          />
        ) : item.previewKind === 'image' ? (
          <div className="resource-preview-image">
            <img
              className="resource-image"
              src={api.resourceContentUrl(item.id)}
              alt={item.name}
            />
          </div>
        ) : (
          <div className="resource-unsupported">
            <Icon name="document" size={30} className="resource-unsupported-icon" />
            <p>这种格式不支持在线预览</p>
            <p className="resource-unsupported-hint">下载后可以用本地应用打开。</p>
            <a
              href={api.resourceContentUrl(item.id, true)}
              download={item.fileName}
              className="btn btn-ghost"
            >
              下载文件
            </a>
          </div>
        )}
      </section>
    </div>
  )
}
