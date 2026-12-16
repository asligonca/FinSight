import { useCallback, useEffect, useRef, useState } from 'react'
import { api } from '../api.js'
import { useAuth } from '../auth.jsx'
import { Alert, Dialog, Icon, SelectField } from '../components.jsx'
import { SESSION_EXPIRED, errorText, translateMessage } from '../errors.js'
import { formatSignedMoney } from '../money.js'

const STATEMENT_BANKS = 'Akbank Axess'
const GENERIC_BANK = 'GENERIC'

const dateFormat = new Intl.DateTimeFormat('tr-TR', { day: 'numeric', month: 'long', year: 'numeric' })
const stampFormat = new Intl.DateTimeFormat('tr-TR', { day: 'numeric', month: 'long', year: 'numeric', hour: '2-digit', minute: '2-digit' })

const SAMPLE = '﻿Tarih;Açıklama;Tutar;Kategori\r\n01.12.2026;Market alışverişi;-1.234,56;Market\r\n03.12.2026;Aylık maaş;25.000,00;Maaş\r\n05.12.2026;Otobüs kartı;-150,00;Ulaşım\r\n'

const rowDate = (iso) => {
  const [y, m, d] = iso.split('-').map(Number)
  return dateFormat.format(new Date(y, m - 1, d))
}

function downloadSample() {
  const url = URL.createObjectURL(new Blob([SAMPLE], { type: 'text/csv;charset=utf-8' }))
  const a = document.createElement('a')
  a.href = url
  a.download = 'ornek-islemler.csv'
  document.body.appendChild(a)
  a.click()
  a.remove()
  URL.revokeObjectURL(url)
}

function initialRows(preview) {
  return preview.rows.map((r) => {
    const blocked = r.errors.length > 0
    return {
      checked: !blocked && !r.alreadyImported,
      categoryId: r.suggestedCategoryId ? String(r.suggestedCategoryId) : '',
    }
  })
}

function RecentImports({ items, error, confirm, busyId, onAsk, onCancel, onDelete }) {
  let body
  if (error) body = <Alert>{errorText(error)}</Alert>
  else if (items === null) body = <p className="muted">Yükleniyor…</p>
  else if (items.length === 0) body = <p className="muted">Henüz içe aktarma yok</p>
  else {
    body = (
      <ul className="imp-recent-list">
        {items.map((it) => (
          <li key={it.id}>
            <div className="imp-recent-row">
              <span className="imp-recent-main">
                <b>{it.fileName}</b>
                <small>{it.rowCount} işlem · {stampFormat.format(new Date(it.createdAt))}</small>
              </span>
              <button type="button" id={`imp-undo-${it.id}`} className="btn btn-line btn-sm btn-danger-line" aria-label={`${it.fileName} içe aktarmasını geri al`} onClick={() => onAsk(it)} disabled={busyId === it.id}>Geri al</button>
            </div>
            {confirm === it.id && (
              <div className="confirm" role="group" aria-labelledby={`imp-ask-${it.id}`}>
                <p id={`imp-ask-${it.id}`}>Bu içe aktarmadaki {it.rowCount} işlem silinsin mi?</p>
                <div className="form-actions">
                  <button type="button" className="btn btn-line btn-sm" onClick={() => onCancel(it)} disabled={busyId === it.id}>Vazgeç</button>
                  <button type="button" data-primary className="btn btn-danger btn-sm" onClick={() => onDelete(it)} disabled={busyId === it.id}>{busyId === it.id ? 'Geri alınıyor…' : 'Evet, geri al'}</button>
                </div>
              </div>
            )}
          </li>
        ))}
      </ul>
    )
  }
  return (
    <section className="imp-recent" aria-labelledby="imp-recent-title">
      <h3 id="imp-recent-title">Son içe aktarmalar</h3>
      {body}
    </section>
  )
}

export default function ImportDialog({ categories, cards = [], initialCardId = '', onClose, onChanged, onImported }) {
  const { token, logout } = useAuth()
  const [step, setStep] = useState('choose')
  const [cardId, setCardId] = useState(initialCardId ? String(initialCardId) : '')
  const [autoCard, setAutoCard] = useState(false)
  const [fileName, setFileName] = useState('')
  const [fileError, setFileError] = useState(null)
  const [reading, setReading] = useState(false)
  const [preview, setPreview] = useState(null)
  const [rows, setRows] = useState([])
  const [rowErrors, setRowErrors] = useState({})
  const [submitError, setSubmitError] = useState(null)
  const [busy, setBusy] = useState(false)
  const [recent, setRecent] = useState(null)
  const [recentError, setRecentError] = useState(null)
  const [confirm, setConfirm] = useState(null)
  const [undoBusy, setUndoBusy] = useState(null)
  const [undoStatus, setUndoStatus] = useState(null)
  const [undoError, setUndoError] = useState(null)
  const root = useRef(null)
  const fileInput = useRef(null)

  const guard = useCallback((err) => {
    if (err?.status === 401) { logout(SESSION_EXPIRED); return true }
    return false
  }, [logout])

  const loadRecent = useCallback(async () => {
    try {
      setRecent(await api.imports(token))
      setRecentError(null)
    } catch (err) {
      if (!guard(err)) setRecentError(err)
    }
  }, [token, guard])

  useEffect(() => { loadRecent() }, [loadRecent])

  useEffect(() => {
    if (confirm) root.current?.querySelector('[data-primary]')?.focus()
  }, [confirm])

  const [dragging, setDragging] = useState(false)

  function choose(e) {
    const file = e.target.files?.[0]
    if (file) processFile(file)
  }

  function drop(e) {
    e.preventDefault()
    setDragging(false)
    const file = e.dataTransfer?.files?.[0]
    if (file && !reading) processFile(file)
  }

  async function processFile(file) {
    setFileError(null)
    setUndoStatus(null)
    setUndoError(null)
    setReading(true)
    try {
      let result = await api.previewImport(token, file, cardId)
      const matches = !cardId && result.cardLastFour ? cards.filter((c) => c.lastFour === result.cardLastFour) : []
      if (matches.length === 1) {
        // The statement names its card: preview again with it so duplicate checks match what will be imported.
        result = await api.previewImport(token, file, String(matches[0].id))
        setCardId(String(matches[0].id))
        setAutoCard(true)
      } else {
        setAutoCard(false)
      }
      setPreview(result)
      setRows(initialRows(result))
      setRowErrors({})
      setSubmitError(null)
      setFileName(result.fileName || file.name)
      setStep('preview')
    } catch (err) {
      if (guard(err)) return
      const message = [].concat(err?.fieldErrors?.file ?? err?.fieldErrors?.cardId ?? [])[0]
      setFileError(message ? translateMessage(message) : errorText(err))
    } finally {
      setReading(false)
      if (fileInput.current) fileInput.current.value = ''
    }
  }

  const activeFor = (type) => categories.filter((c) => c.type === type && !c.archived)

  function patchRow(i, patch) {
    setRows(rows.map((r, j) => (j === i ? { ...r, ...patch } : r)))
    if (rowErrors[i]) setRowErrors({ ...rowErrors, [i]: undefined })
  }

  const checkedIdx = preview ? preview.rows.map((_, i) => i).filter((i) => rows[i]?.checked) : []
  const missingCategory = checkedIdx.some((i) => !rows[i].categoryId)

  async function submit() {
    if (!checkedIdx.length || missingCategory) return
    const payload = checkedIdx.map((i) => {
      const r = preview.rows[i]
      return {
        line: r.line,
        type: r.type,
        amount: Math.abs(Number(r.amount)).toFixed(2),
        occurredOn: r.occurredOn,
        categoryId: Number(rows[i].categoryId),
        description: r.description || null,
      }
    })
    setBusy(true)
    setSubmitError(null)
    setRowErrors({})
    try {
      const result = await api.confirmImport(token, cardId ? { fileName, cardId: Number(cardId), rows: payload } : { fileName, rows: payload })
      onImported(result)
    } catch (err) {
      setBusy(false)
      if (guard(err)) return
      const mapped = {}
      const rest = []
      for (const [key, value] of Object.entries(err?.fieldErrors || {})) {
        const m = /^rows\[(\d+)\]/.exec(key)
        const text = translateMessage([].concat(value)[0])
        if (m && checkedIdx[Number(m[1])] !== undefined) {
          const idx = checkedIdx[Number(m[1])]
          mapped[idx] = [...(mapped[idx] || []), text]
        } else rest.push(text)
      }
      setRowErrors(mapped)
      setSubmitError(rest.length ? { text: rest[0] } : Object.keys(mapped).length ? null : err)
    }
  }

  async function undo(item) {
    setUndoBusy(item.id)
    setUndoStatus(null)
    setUndoError(null)
    try {
      await api.deleteImport(token, item.id)
      setConfirm(null)
      setUndoStatus(`${item.rowCount} işlem geri alındı`)
      await loadRecent()
      onChanged()
    } catch (err) {
      if (guard(err)) return
      setConfirm(null)
      setUndoError(errorText(err))
      loadRecent()
    } finally {
      setUndoBusy(null)
    }
  }

  function cancelConfirm(item) {
    setConfirm(null)
    requestAnimationFrame(() => document.getElementById(`imp-undo-${item.id}`)?.focus())
  }

  function back() {
    setStep('choose')
    setPreview(null)
    if (autoCard) {
      setCardId(initialCardId ? String(initialCardId) : '')
      setAutoCard(false)
    }
    setSubmitError(null)
    requestAnimationFrame(() => document.getElementById('imp-file')?.focus())
  }

  return (
    <Dialog id="imp-title" title="Dosyadan içe aktar" onClose={onClose} busy={busy || reading} wide>
      <div ref={root}>
        {step === 'choose' ? (
          <>
            <ol className="imp-steps">
              <li><span>1</span>Bankandan ekstreni ya da hesap hareketlerini PDF veya Excel olarak indir (CSV de olur)</li>
              <li><span>2</span>Dosyayı aşağıya bırak ya da seç</li>
              <li><span>3</span>Satırları kontrol et ve aktar</li>
            </ol>
            {cards.length > 0 && (
              <div className="imp-card">
                <SelectField id="imp-card" label="Hangi kart?" hint="İsteğe bağlı. Seçersen bu dosyadaki tüm işlemler bu karta bağlanır. Aynı dosyayı daha önce kartsız aktardıysan, kart seçince tekrar aktarılmış sayılmayabilir." value={cardId} onChange={(e) => setCardId(e.target.value)} disabled={reading}>
                  <option value="">Kart seçme</option>
                  {cards.map((c) => <option key={c.id} value={c.id}>{c.name}{c.lastFour ? ` •••• ${c.lastFour}` : ''}</option>)}
                </SelectField>
              </div>
            )}
            <div
              className={`imp-drop${dragging ? ' is-over' : ''}${fileError ? ' has-error' : ''}${reading ? ' is-busy' : ''}`}
              onDragOver={(e) => { e.preventDefault(); if (!dragging) setDragging(true) }}
              onDragLeave={() => setDragging(false)}
              onDrop={drop}
            >
              <span className="imp-drop-ico" aria-hidden="true"><Icon name="upload" size={26} /></span>
              <label htmlFor="imp-file" className="imp-drop-title">CSV dosyası, Excel ya da PDF ekstre seç</label>
              <span className="imp-drop-hint">ya da dosyayı buraya sürükleyip bırak</span>
              <input ref={fileInput} id="imp-file" name="imp-file" className="imp-file" type="file" accept=".csv,text/csv,.pdf,application/pdf,.xlsx,.xls,application/vnd.openxmlformats-officedocument.spreadsheetml.sheet,application/vnd.ms-excel" aria-invalid={fileError ? 'true' : undefined} aria-describedby={fileError ? 'imp-file-err' : undefined} onChange={choose} disabled={reading} />
            </div>
            {fileError && <p className="err" id="imp-file-err">{fileError}</p>}
            <div className="imp-status" aria-live="polite">{reading && <p className="muted">Dosya okunuyor…</p>}</div>
            <div className="imp-format">
              <p className="imp-format-title">Dosyada olması gerekenler</p>
              <p className="imp-cols">
                <span className="tag tag-info">Tarih (zorunlu)</span>
                <span className="tag tag-info">Tutar (zorunlu)</span>
                <span className="tag">Açıklama</span>
                <span className="tag">Kategori</span>
                <span className="tag">Tür</span>
              </p>
              <p className="imp-help">Giderleri eksi (−) tutarla ya da Tür sütununda 'Gider' yazarak belirtebilirsin.</p>
              <p className="imp-help">PDF ekstre: bankanın verdiği PDF'i olduğu gibi yükleyebilirsin. {STATEMENT_BANKS} ekstreleri tam tanınır; diğer bankalarda tarih ve tutar içeren satırlar bulunur, ön izlemede kontrol et. Kart borcu ödemeleri ve toplam satırları atlanır.</p>
              <button type="button" className="btn btn-line btn-sm" onClick={downloadSample}><Icon name="download" size={15} />Örnek dosyayı indir</button>
            </div>
            <div className="imp-status" aria-live="polite">
              {undoStatus && <Alert kind="ok">{undoStatus}</Alert>}
            </div>
            {undoError && <Alert>{undoError}</Alert>}
            <RecentImports items={recent} error={recentError} confirm={confirm} busyId={undoBusy} onAsk={(it) => { setUndoStatus(null); setUndoError(null); setConfirm(it.id) }} onCancel={cancelConfirm} onDelete={undo} />
          </>
        ) : (
          <>
            <div className="imp-summary-box">
              <span className="imp-file-ico" aria-hidden="true"><Icon name="file" size={20} /></span>
              <div>
                <b className="imp-file-name">{fileName}</b>
                <p className="imp-summary" aria-live="polite">{preview.totalRows} satır okundu · {preview.validRows} geçerli · {preview.alreadyImportedRows} daha önce aktarılmış</p>
                {preview.bank && <p className="imp-summary">PDF ekstre: {preview.bank === GENERIC_BANK ? 'banka tanınmadı, genel okuyucu kullanıldı' : preview.bank}</p>}
                {cardId && <p className="imp-summary">Kart: {cards.find((c) => String(c.id) === cardId)?.name}{autoCard ? ' (ekstredeki kart numarasından seçildi)' : ''}</p>}
              </div>
            </div>
            {preview.bank === GENERIC_BANK && <Alert kind="info">Bu bankayı tanımıyoruz, satırları tarih ve tutara bakarak bulduk. Toplam ya da ödeme gibi işlem olmayan bir satır gelirse işaretini kaldır; gelir/gider yönünü de kontrol et.</Alert>}
            <p className="imp-help imp-help-tight">Aktarmak istemediğin satırların işaretini kaldır, her satır için bir kategori seç.</p>
            {submitError && <Alert>{submitError.text || errorText(submitError)}</Alert>}
            <div className="imp-scroll">
              <table className="imp-table">
                <caption className="sr-only">İçe aktarılacak satırlar</caption>
                <thead>
                  <tr>
                    <th scope="col">Aktar</th>
                    <th scope="col">Satır</th>
                    <th scope="col">Tarih</th>
                    <th scope="col">Açıklama</th>
                    <th scope="col" className="imp-num">Tutar</th>
                    <th scope="col">Kategori</th>
                  </tr>
                </thead>
                <tbody>
                  {preview.rows.map((r, i) => {
                    const state = rows[i]
                    const hasErrors = r.errors.length > 0
                    const serverErrors = rowErrors[i] || []
                    const options = r.type ? activeFor(r.type) : []
                    const hasSelected = options.some((c) => String(c.id) === state.categoryId)
                    return (
                      <tr key={r.line} className={hasErrors ? 'imp-row is-bad' : 'imp-row'}>
                        <td data-label="Aktar">
                          <input type="checkbox" aria-label={`Satır ${r.line} aktar`} checked={state.checked} disabled={hasErrors || busy} onChange={(e) => patchRow(i, { checked: e.target.checked })} />
                        </td>
                        <td data-label="Satır">{r.line}</td>
                        <td data-label="Tarih">{r.occurredOn ? rowDate(r.occurredOn) : '—'}</td>
                        <td data-label="Açıklama">
                          <div className="imp-desc">
                            <span>{r.description || '—'}</span>
                          {(r.alreadyImported || r.possibleDuplicate) && (
                            <span className="imp-tags">
                              {r.alreadyImported && <span className="tag tag-warn">Daha önce aktarıldı</span>}
                              {r.possibleDuplicate && <span className="tag tag-info">Benzer işlem var</span>}
                            </span>
                          )}
                          {[...r.errors.map(translateMessage), ...serverErrors].map((text, k) => <span key={k} className="imp-err" role={serverErrors.length ? 'alert' : undefined}>{text}</span>)}
                          </div>
                        </td>
                        <td data-label="Tutar" className="imp-num">{r.amount !== null && r.type ? <strong className={r.type === 'INCOME' ? 'pos' : 'tx-out'}>{formatSignedMoney(r.amount, r.type)}</strong> : '—'}</td>
                        <td data-label="Kategori">
                          <select aria-label={`Satır ${r.line} kategori`} value={hasSelected ? state.categoryId : ''} onChange={(e) => patchRow(i, { categoryId: e.target.value })} disabled={!r.type || hasErrors || busy}>
                            <option value="">Kategori seç</option>
                            {options.map((c) => <option key={c.id} value={c.id}>{c.name}</option>)}
                          </select>
                        </td>
                      </tr>
                    )
                  })}
                </tbody>
              </table>
            </div>
            {missingCategory && <p className="err imp-block" id="imp-missing">Seçili satırların hepsine kategori seç</p>}
            <div className="form-actions">
              <button type="button" className="btn btn-line" onClick={back} disabled={busy}>Geri</button>
              <button type="button" className="btn btn-solid" onClick={submit} disabled={busy || !checkedIdx.length || missingCategory} aria-describedby={missingCategory ? 'imp-missing' : undefined}>{busy ? 'Aktarılıyor…' : `${checkedIdx.length} işlemi aktar`}</button>
            </div>
          </>
        )}
      </div>
    </Dialog>
  )
}
