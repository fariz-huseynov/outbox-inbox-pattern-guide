import { defineConfig } from 'vitepress'
import { steps, parts, repo } from './steps'
import site from './site.json'

// Everything project-specific comes from site.json (written by the factory's plan step).
const base = `/${site.slug}/`
const siteUrl = `https://${site.owner}.github.io${base}`
const siteName = site.siteName
const homeTitle = site.homeTitle
const homeDescription = site.homeDescription
const total = steps.length

// Search-friendly title and description for every page.
const pageMeta: Record<string, { title?: string, description: string }> = {}
for (const p of site.extraPages ?? []) pageMeta[p.path] = { title: p.title, description: p.description }
for (const st of steps) {
  pageMeta[`guide/${st.slug}.md`] = {
    title: `Step ${st.n}: ${st.seoTitle}`,
    description: `${st.summary} Step ${st.n} of ${total} in ${site.seriesPhrase}.`,
  }
}
const urlFor = (relativePath: string) => siteUrl + relativePath.replace(/(^|\/)index\.md$/, '$1').replace(/\.md$/, '')

export default defineConfig({
  title: site.shortTitle,
  titleTemplate: `:title | ${site.titleSuffix}`,
  description: homeDescription,
  lang: 'en-US',
  base,
  cleanUrls: true,
  lastUpdated: true,
  srcExclude: ['**/node_modules/**'],
  // The guide links to the app running on your own machine.
  ignoreDeadLinks: [/^https?:\/\/localhost/],

  head: [
    ['link', { rel: 'icon', type: 'image/svg+xml', href: `${base}favicon.svg` }],
    ['link', { rel: 'preconnect', href: 'https://fonts.googleapis.com' }],
    ['link', { rel: 'preconnect', href: 'https://fonts.gstatic.com', crossorigin: '' }],
    ['link', {
      rel: 'stylesheet',
      href: 'https://fonts.googleapis.com/css2?family=Archivo:wdth,wght@112..125,500..800&family=IBM+Plex+Mono:wght@400;500;600&family=IBM+Plex+Sans:ital,wght@0,400;0,500;0,600;1,400&display=swap',
    }],
    ['meta', { name: 'theme-color', content: '#0f3b6e' }],
    ['meta', { name: 'author', content: site.owner }],
    ['meta', { property: 'og:site_name', content: siteName }],
    ['meta', { property: 'og:locale', content: 'en_US' }],
    ['meta', { property: 'og:image', content: `${siteUrl}og.png` }],
    ['meta', { property: 'og:image:width', content: '1200' }],
    ['meta', { property: 'og:image:height', content: '630' }],
    ['meta', { name: 'twitter:card', content: 'summary_large_image' }],
    ['meta', { name: 'twitter:image', content: `${siteUrl}og.png` }],
  ],

  sitemap: { hostname: siteUrl },

  // Per-page title and description (used by search results and link previews).
  transformPageData(pageData) {
    const meta = pageMeta[pageData.relativePath]
    if (pageData.relativePath === 'index.md') {
      pageData.title = homeTitle
      pageData.titleTemplate = false
      pageData.description = homeDescription
    } else if (meta) {
      if (meta.title) pageData.title = meta.title
      pageData.description = meta.description
    }
  },

  // Canonical URL, Open Graph / Twitter tags and structured data for each page.
  transformHead({ pageData }) {
    const url = urlFor(pageData.relativePath)
    const isHome = pageData.relativePath === 'index.md'
    const title = isHome ? homeTitle : `${pageData.title} | ${siteName}`
    const description = pageData.description || homeDescription
    const data = isHome
      ? {
          '@context': 'https://schema.org',
          '@graph': [
            { '@type': 'WebSite', name: siteName, url: siteUrl, description: homeDescription, inLanguage: 'en' },
            {
              '@type': 'ItemList',
              name: 'Steps',
              itemListElement: steps.map((st, i) => ({ '@type': 'ListItem', position: i + 1, name: `Step ${st.n}: ${st.title}`, url: `${siteUrl}guide/${st.slug}` })),
            },
          ],
        }
      : {
          '@context': 'https://schema.org',
          '@graph': [
            {
              '@type': 'TechArticle',
              headline: pageData.title,
              description,
              url,
              inLanguage: 'en',
              proficiencyLevel: 'Beginner',
              dependencies: '.NET 10 SDK',
              isPartOf: { '@type': 'WebSite', name: siteName, url: siteUrl },
              author: { '@type': 'Person', name: site.owner, url: `https://github.com/${site.owner}` },
              ...(pageData.lastUpdated ? { dateModified: new Date(pageData.lastUpdated).toISOString() } : {}),
            },
            {
              '@type': 'BreadcrumbList',
              itemListElement: [
                { '@type': 'ListItem', position: 1, name: 'Guide', item: siteUrl },
                { '@type': 'ListItem', position: 2, name: pageData.title, item: url },
              ],
            },
          ],
        }
    return [
      ['link', { rel: 'canonical', href: url }],
      ['meta', { property: 'og:type', content: isHome ? 'website' : 'article' }],
      ['meta', { property: 'og:url', content: url }],
      ['meta', { property: 'og:title', content: title }],
      ['meta', { property: 'og:description', content: description }],
      ['meta', { name: 'twitter:title', content: title }],
      ['meta', { name: 'twitter:description', content: description }],
      ['script', { type: 'application/ld+json' }, JSON.stringify(data)],
    ]
  },

  markdown: {
    theme: { light: 'github-light', dark: 'github-dark' },
    config(md) {
      // The guide links to source files with paths like ../../src/... (they work on GitHub).
      // On the website those files don't exist, so point them at the file on GitHub instead.
      const render = md.renderer.rules.link_open ?? ((t, i, o, _e, s) => s.renderToken(t, i, o))
      md.renderer.rules.link_open = (tokens, idx, options, env, self) => {
        const href = tokens[idx].attrGet('href')
        if (href && href.startsWith('../../')) {
          tokens[idx].attrSet('href', `${repo}/blob/main/${href.replace(/^(\.\.\/)+/, '')}`)
          tokens[idx].attrSet('target', '_blank')
          tokens[idx].attrSet('rel', 'noreferrer')
        }
        return render(tokens, idx, options, env, self)
      }
    },
  },

  themeConfig: {
    logo: { src: '/logo.svg', alt: '' },
    siteTitle: site.shortTitle,
    nav: [
      { text: 'Start the guide', link: `/guide/${steps[0].slug}` },
      ...(site.extraPages ?? []).map(p => ({ text: p.title, link: '/' + p.path.replace(/\.md$/, '') })),
    ],
    sidebar: {
      '/guide/': [
        ...parts.map(p => ({
          text: p.name,
          items: steps.filter(s => s.part === p.n).map(s => ({ text: `${s.n}  ${s.title}`, link: `/guide/${s.slug}` })),
        })),
        ...((site.extraPages ?? []).length ? [{
          text: 'Reference',
          items: site.extraPages.map(p => ({ text: p.title, link: '/' + p.path.replace(/\.md$/, '') })),
        }] : []),
      ],
    },
    socialLinks: [{ icon: 'github', link: repo }],
    search: { provider: 'local' },
    outline: { level: [2, 3], label: 'On this page' },
    editLink: { pattern: `${repo}/edit/main/docs/:path`, text: 'Suggest a change on GitHub' },
    docFooter: { prev: 'Previous step', next: 'Next step' },
    footer: {
      message: 'MIT licensed. Every step is a commit: <code>git checkout step-01</code>.',
      copyright: site.footer,
    },
  },
})
