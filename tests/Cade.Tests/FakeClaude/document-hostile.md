# A document that tries things

<script>fetch('https://example.com/steal')</script>

A tag in a line: <img src="https://example.com/pixel.png" onerror="alert(1)"> and <b>bold</b>.

![A picture from the network](https://example.com/picture.png)

![A picture that is no file of the run](pictures/absent.png)

[A link without https](http://example.com/page), [a script link](javascript:alert(1)) and [a good link](https://example.com/page).

Stored references: &lt;b&gt; and &#91;x&#93; and &amp;.

> > > > > > > > > > > > > > > > > > > > > > > > > > > > > > Thirty quotes deep.

```mermaid
flowchart LR
  A@{ img: "https://example.com/in-diagram.png", label: "A picture on another host", w: 60, h: 60 } --> B[Next]
```

```mermaid
flowchart LR
  C[Click me] --> D[Next]
  click C "https://example.com/click" "A link on another host"
```

```mermaid
flowchart LR
  E[Styled] --> F[Next]
  style E fill:url(https://example.com/style.png)
```
